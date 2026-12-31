using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Win32.SafeHandles;
using SceneTrove.Kernel;
namespace SceneTrove.Adapters.Models;

// Hold the approved runtime, weights and ancestor directories until every dependent process exits.
internal sealed class PinnedModel : IDisposable
{
    public string Root { get; }
    readonly List<SafeFileHandle> held = [];
    readonly Dictionary<string,(DateTime Modified, HashSet<string> Names)> folders = new(StringComparer.Ordinal);

    public static PinnedModel Component(string role, string root, CancellationToken ct)
    {
        var spec = ModelPackages.ByRole(role);
        var files = ModelPackages.Members(spec, ModelFiles.Read(Path.Combine(root, "SHA256SUMS.txt"), 8 << 20));
        files.Add("SHA256SUMS.txt", spec.Seal);
        return new(root, files, ct);
    }

    public static PinnedModel Native(string root,string search,CancellationToken ct)
    {
        var contents=ModelPackages.Members(ModelPackages.ByRole("Search"),
            ModelFiles.Read(Path.Combine(search,"SHA256SUMS.txt"),8<<20));
        var members=contents.Where(p=>p.Key.StartsWith("gem/",StringComparison.Ordinal))
            .ToDictionary(p=>p.Key[4..],p=>p.Value,StringComparer.Ordinal);
        if(members.Count!=8 || members["model.safetensors"]!=ModelPackages.Weights ||
            !members.ContainsKey("config.json") || !members.ContainsKey("tokenizer.json"))
            throw new ReadFailure("incompatible_model");
        var path=ModelFiles.Check(root);
        var files=Directory.EnumerateFileSystemEntries(path).Take(9).Select(Path.GetFileName).ToArray();
        if(files.Length!=8 || files.Any(f=>f==null || !members.ContainsKey(f)))
            throw new ReadFailure("incompatible_model");
        var proof=new PinnedModel(path,members,ct);
        try
        {
            using var weights=ModelFiles.Open(Path.Combine(path,"model.safetensors"));
            CustomWeights.ValidateLayout(weights);
            proof.Check(ct);
            return proof;
        }
        catch {proof.Dispose();throw;}
    }

    public static PinnedModel Custom(string root, string search, CustomWeights custom, CancellationToken ct)
    {
        var files = ModelPackages.Members(ModelPackages.ByRole("Search"),
            ModelFiles.Read(Path.Combine(search, "SHA256SUMS.txt"), 8 << 20));
        var data = files.Where(p => p.Key.StartsWith("gem/", StringComparison.Ordinal))
            .ToDictionary(x => x.Key, x => x.Value, StringComparer.Ordinal);
        data["gem/model.safetensors"] = custom.Sha256;
        data.Add("model.stmodel", ModelFiles.Hash(JsonSerializer.SerializeToUtf8Bytes(custom, ModelPackages.Json)));
        return new(root, data, ct);
    }

    PinnedModel(string root, Dictionary<string,string> expected, CancellationToken ct)
    {
        Root = ModelFiles.Check(root);
        long remaining=8L<<30;
        try
        {
            for (var dir = Directory.GetParent(root); dir?.Parent != null; dir = dir.Parent)
                held.Add(ModelFiles.PinDirectory(dir.FullName));
            var bytes = new byte[1024 * 1024];
            void Visit(string folder, int depth)
            {
                if (depth > 24) throw new ReadFailure("invalid_model");
                held.Add(ModelFiles.PinDirectory(folder));
                var members = new HashSet<string>(StringComparer.Ordinal);
                folders.Add(folder, (Directory.GetLastWriteTimeUtc(folder), members));
                foreach (var file in Directory.EnumerateFileSystemEntries(folder))
                {
                    ct.ThrowIfCancellationRequested();
                    if (!members.Add(file)) throw new ReadFailure("invalid_model");
                    var attributes = File.GetAttributes(file);
                    if (attributes.HasFlag(FileAttributes.ReparsePoint)) throw new ReadFailure("invalid_model_path");
                    if (attributes.HasFlag(FileAttributes.Directory)) { Visit(file, depth + 1); continue; }
                    string name = Path.GetRelativePath(root, file).Replace('\\', '/');
                    if (!expected.Remove(name, out var digest)) throw new ReadFailure("invalid_model");
                    var pinned = ModelFiles.PinFile(file);
                    held.Add(pinned);
                    if((remaining-=RandomAccess.GetLength(pinned))<0)throw new ReadFailure("invalid_model");
                    using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                    long offset = 0;
                    for (int n; (n = RandomAccess.Read(pinned, bytes, offset)) != 0;)
                    {
                        ct.ThrowIfCancellationRequested();
                        hash.AppendData(bytes, 0, n);
                        offset += n;
                    }
                    if (Convert.ToHexStringLower(hash.GetHashAndReset()) != digest)
                        throw new ReadFailure("invalid_model");
                }
                if (members.Count == 0) throw new ReadFailure("invalid_model");
            }
            Visit(root, 0);
            if (expected.Count != 0) throw new ReadFailure("invalid_model");
            Check(ct);
        }
        catch { Dispose(); throw; }
    }

    public void Check(CancellationToken ct)
    {
        foreach (var (path, state) in folders)
        {
            ct.ThrowIfCancellationRequested();
            if (Directory.GetLastWriteTimeUtc(path) != state.Modified ||
                !state.Names.SetEquals(Directory.EnumerateFileSystemEntries(path)))
                throw new ReadFailure("invalid_model");
        }
    }

    public void Dispose()
    {
        foreach (var handle in held) handle.Dispose();
        held.Clear();
    }
}
