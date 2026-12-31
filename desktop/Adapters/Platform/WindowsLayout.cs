using System.Text;
using System.Security.Cryptography;
using SceneTrove.Kernel;

namespace SceneTrove.Adapters.Platform;

// An adjacent portable marker selects fixed sibling folders. It never supplies a path or a grant.
public sealed record WindowsLayout(string Program,string DefaultRoot,string Account,string Models,string Cache,
    string Edition,bool Portable)
{
    public const string PortableMarker="{\"format\":1,\"mode\":\"portable\"}";
    public string Settings=>Path.Combine(Account,"SceneTroveStudio");
    public ManagedHomes Homes=>new(DefaultRoot,Settings,Program);

    public static bool PortablePackage(string directory)
    {
        var program=FileIdentity.Plain(directory);
        return IsPortable(program,Path.GetDirectoryName(program)??throw new ReadFailure("invalid_layout"));
    }

    static bool IsPortable(string program,string parent)
    {
        if(!Path.GetFileName(program).Equals("App",StringComparison.OrdinalIgnoreCase))return false;
        var marker=Path.Combine(parent,"Portable.json");
        if(new FileInfo(marker).LinkTarget!=null)throw new ReadFailure("invalid_layout");
        if(!Path.Exists(marker))return false;
        using var file=new FileStream(marker,FileMode.Open,FileAccess.Read,FileShare.Read);
        var id=FileIdentity.Inspect(file.SafeFileHandle,marker,false);
        if(id.Length!=PortableMarker.Length)throw new ReadFailure("invalid_layout");
        Span<byte> bytes=stackalloc byte[PortableMarker.Length];
        file.ReadExactly(bytes);
        if(!bytes.SequenceEqual(Encoding.ASCII.GetBytes(PortableMarker)))throw new ReadFailure("invalid_layout");
        return true;
    }

    // Hash just the application and distributable documentation. Never enumerate UserData, Cache or Models.
    public Task<int> CheckPayloadAsync(CancellationToken ct)=>Task.Run(()=>
    {
        if(!Path.GetFileName(Program).Equals("App",StringComparison.OrdinalIgnoreCase))return 0;
        using var root=new ArchiveFiles.Folder(Path.GetDirectoryName(Program)!);
        var text=new UTF8Encoding(false,true);
        if(text.GetString(root.Small("VERSION",256)).Trim()!=Edition)throw new ReadFailure("version_mismatch");
        var lines=text.GetString(root.Small("Payload.sha256",1<<20)).Split('\n',StringSplitOptions.RemoveEmptyEntries);
        var paths=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if(lines.Length is <1 or >4096)throw new ReadFailure("manifest_mismatch");
        foreach(var line in lines)
        {
            ct.ThrowIfCancellationRequested();
            if(line.Length<=66 || line.Substring(64,2)!="  ")throw new ReadFailure("manifest_mismatch");
            var key=line[66..].TrimEnd('\r');
            if(!ArchiveFiles.Key(key) || !paths.Add(key) ||
                !key.StartsWith("App/",StringComparison.Ordinal) && !key.StartsWith("Notices/",StringComparison.Ordinal) &&
                key is not ("VERSION" or "Readme.md" or "Guide.zh.md" or "Guide.en.md" or "Privacy.md" or
                    "MCP.md" or "Changes.md" or "Recovery.md" or "Compatibility.md" or "Acceptance.md" or "UE.md"))
                throw new ReadFailure("manifest_mismatch");
            using var stream=root.Open(key);
            if(stream.Length>256L<<20 || Convert.ToHexStringLower(SHA256.HashData(stream))!=line[..64])
                throw new ReadFailure("manifest_mismatch");
        }
        if(!paths.IsSupersetOf(["VERSION","App/SceneTrove.Avalonia.exe","App/SceneTrove.Avalonia.dll",
            "App/SceneTrove.Mcp.exe","Guide.en.md","Guide.zh.md","Notices/LICENSE"]))throw new ReadFailure("manifest_mismatch");
        return paths.Count;
    },ct);

    // Keep the installed stable channel's settings between full upgrades. Never adopt
    // a prerelease profile silently. Portable packages remain rooted next to App.
    public static bool Stable(string edition) => Version.TryParse(edition, out var version) &&
        version.Build >= 0 && version.Revision < 0 && version.ToString(3) == edition;

    public static WindowsLayout Open(string directory,string user,string edition,bool explicitPortable=false)
    {
        var program=FileIdentity.Plain(directory);
        var parent=Path.GetDirectoryName(program)??throw new ReadFailure("invalid_layout");
        if(edition.Length is 0 or >90 || !char.IsAsciiLetterOrDigit(edition[0]) ||
            !edition.All(c=>char.IsAsciiLetterOrDigit(c) || c is '.' or '-'))throw new ReadFailure("invalid_layout");
        var portable=IsPortable(program,parent) || explicitPortable;
        var root=portable ? parent : Stable(edition) ? Path.Combine(FileIdentity.Plain(user),"SceneTrove","Windows")
            : Path.Combine(FileIdentity.Plain(user),"SceneTroveCandidates",edition);
        var locations=new WindowsLayout(program,Path.Combine(root,"UserData"),Path.Combine(root,"UserData","Settings"),
            Path.Combine(root,"Models"),Path.Combine(root,"Cache"),edition,portable);
        var targets=new[]{locations.DefaultRoot,locations.Account,locations.Models,locations.Cache};
        var paths=new LocalSources();
        foreach(var target in targets)
            if(paths.Overlaps(program,FileIdentity.Plain(target,true)))throw new ReadFailure("invalid_layout");
        foreach(var target in targets)
        {
            Directory.CreateDirectory(FileIdentity.Plain(target,true));
            _=FileIdentity.Plain(target);
        }
        return locations;
    }
}
