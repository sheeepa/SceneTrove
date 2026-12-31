using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SceneTrove.Kernel;
namespace SceneTrove.Adapters.Models;

// Data only. No imports, package scripts, processor code, arbitrary file names or external references.
// Adapted weights must use the exact tensor shapes and the installed model's tokenizer and processor.
internal sealed record CustomWeights(int Schema, string Name, string Revision, string Source, string License,
    string Adapter, string BaseRevision, string Storage, int Dimension, string Sha256, bool ReuseInstalled = false)
{
    const long PayloadBytes = 1_488_743_984L;
    const string TensorLayout = "43f175b443294ad63cdcbd28ccf448759aa13b2dd4c2ee33c753c208f4dd5dad";
    public string Id() => ModelFiles.Hash(JsonSerializer.SerializeToUtf8Bytes(this, ModelPackages.Json));

    public static CustomWeights Read(string path)
    {
        var data = ModelFiles.Read(path, 16384);
        var spec = JsonSerializer.Deserialize<CustomWeights>(data, ModelPackages.Json) ?? throw new ReadFailure("invalid_model");
        if (spec.Schema != 1 || spec.Adapter != "embeddinggemma-2/semantic-v1" ||
            spec.BaseRevision != ModelPackages.Revision || spec.Storage != "BF16" || spec.Dimension != 768 ||
            spec.Sha256.Length != 64 || !spec.Sha256.All(Uri.IsHexDigit) || spec.Sha256 != spec.Sha256.ToLowerInvariant() ||
            spec.ReuseInstalled && spec.Sha256 != ModelPackages.Weights ||
            new[] { spec.Name, spec.Source, spec.Revision, spec.License }.Any(s =>
                string.IsNullOrWhiteSpace(s) || s.Length > 180 ||
                s.Any(c => char.IsControl(c) || char.GetUnicodeCategory(c) == UnicodeCategory.Format)))
            throw new ReadFailure("incompatible_model");
        return spec;
    }

    public string FileName(string descriptor, string runtime) => ReuseInstalled
        ? Path.Combine(runtime, "gem", "model.safetensors")
        : Path.Combine(Path.GetDirectoryName(descriptor)!, "model.safetensors");

    public static void ValidateLayout(FileStream input)
    {
        Span<byte> length = stackalloc byte[8];
        input.ReadExactly(length);
        long size = BinaryPrimitives.ReadInt64LittleEndian(length);
        if (size is <= 0 or > 1_048_576 || input.Length != size + 8 + PayloadBytes)
            throw new ReadFailure("incompatible_model");
        var header = new byte[(int)size];
        input.ReadExactly(header);
        using var document = JsonDocument.Parse(header, new() { AllowDuplicateProperties = false, MaxDepth = 8 });
        var sorted = new SortedDictionary<string,string>(StringComparer.Ordinal);
        var spans = new SortedDictionary<long,long>();
        foreach (var field in document.RootElement.EnumerateObject())
        {
            if (field.Name == "__metadata__") continue;
            var row = field.Value;
            if (field.Name.Length > 200 || field.Name.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '_' && c != '.') ||
                row.GetProperty("dtype").GetString() != "BF16" || row.EnumerateObject().Count() != 3)
                throw new ReadFailure("incompatible_model");
            var shape = row.GetProperty("shape").EnumerateArray().Select(n => n.GetInt32()).ToArray();
            if (shape.Length > 4 || shape.Any(n => n < 1 || n > 1048576)) throw new ReadFailure("incompatible_model");
            var range = row.GetProperty("data_offsets");
            long start = range[0].GetInt64(), end = range[1].GetInt64();
            if (range.GetArrayLength() != 2 || start < 0 || end > PayloadBytes || end <= start ||
                end - start != shape.Aggregate(2L, (count, n) => checked(count * n)))
                throw new ReadFailure("incompatible_model");
            spans.Add(start, end);
            sorted.Add(field.Name, field.Name + "|BF16|" +
                string.Join(',', shape.Select(n => n.ToString(CultureInfo.InvariantCulture))) + "\n");
        }
        long next = 0;
        foreach (var (start, end) in spans)
        {
            if (start != next) throw new ReadFailure("incompatible_model");
            next = end;
        }
        if (sorted.Count != 1376 || next != PayloadBytes ||
            ModelFiles.Hash(Encoding.ASCII.GetBytes(string.Concat(sorted.Values))) != TensorLayout)
            throw new ReadFailure("incompatible_model");
        input.Position = 0;
    }

    public void Install(string source, string root, string runtime, Action<string,long,long> report, CancellationToken ct)
    {
        if (Read(source) != this) throw new ReadFailure("stale_snapshot");
        using var weights = ModelFiles.Open(FileName(source, runtime));
        ValidateLayout(weights);
        string id = Id();
        var destination = Path.Combine(root, id);
        if (Path.Exists(destination)) throw new ReadFailure("already_installed");
        string incoming = ModelFiles.Folder(root, "incoming-" + Guid.NewGuid().ToString("N"));
        bool same = Sha256 == ModelPackages.Weights;
        ModelFiles.Space(root, same ? 65536 : weights.Length + 64L * 1024 * 1024);
        string? folder = same ? null : ModelFiles.Folder(incoming, "gem");
        using (var output = folder == null ? null : new FileStream(Path.Combine(folder, "model.safetensors"),
            FileMode.CreateNew, FileAccess.Write, FileShare.None))
            CopyChecked(weights, output, Sha256, report, ct);

        if (folder != null)
        {
            var map = ModelPackages.Members(ModelPackages.ByRole("Search"),
                ModelFiles.Read(Path.Combine(runtime, "SHA256SUMS.txt"), 8 << 20));
            foreach (var (name, digest) in map)
            {
                if (!name.StartsWith("gem/", StringComparison.Ordinal) || name == "gem/model.safetensors") continue;
                using var input = ModelFiles.Open(Path.Combine(runtime, name.Replace('/', Path.DirectorySeparatorChar)));
                using var output = new FileStream(Path.Combine(folder, Path.GetFileName(name)),
                    FileMode.CreateNew, FileAccess.Write, FileShare.None);
                CopyChecked(input, output, digest, null, ct);
            }
        }
        ModelFiles.New(Path.Combine(incoming, "model.stmodel"), JsonSerializer.SerializeToUtf8Bytes(this, ModelPackages.Json));
        ct.ThrowIfCancellationRequested();
        Directory.Move(incoming, destination);
    }

    static void CopyChecked(FileStream from, FileStream? to, string expected, Action<string,long,long>? progress,
        CancellationToken ct)
    {
        using var digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var bytes = new byte[1 << 20];
        for (int n; (n = from.Read(bytes)) > 0;)
        {
            ct.ThrowIfCancellationRequested();
            digest.AppendData(bytes, 0, n);
            to?.Write(bytes, 0, n);
            if (from.Position % (16 << 20) == 0 || from.Position == from.Length)
                progress?.Invoke("weights", from.Position, from.Length);
        }
        to?.Flush(true);
        if (Convert.ToHexStringLower(digest.GetHashAndReset()) != expected) throw new ReadFailure("invalid_model");
    }
}
