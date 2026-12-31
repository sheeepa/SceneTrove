using SceneTrove.Kernel;

namespace SceneTrove.Adapters.Platform;

// A single explicitly chosen local reference. Never register it as a source on drop.
public static class ReferenceFile
{
    public const int Maximum=8*1024*1024;
    public static async Task<byte[]> ReadAsync(string name,CancellationToken ct)
    {
        if(!Path.IsPathFullyQualified(name) || Path.GetExtension(name).ToLowerInvariant() is not (".jpg" or ".jpeg" or ".png"))
            throw new ReadFailure("unsupported_file");
        using var parent=new ArchiveFiles.Folder(Path.GetDirectoryName(name)??throw new ReadFailure("unsafe_path"));
        await using var file=parent.Open(Path.GetFileName(name));
        if(file.Length is <1 or >Maximum)throw new ReadFailure("over_budget");
        var bytes=new byte[(int)file.Length];
        await file.ReadExactlyAsync(bytes,ct);
        if(!bytes.AsSpan().StartsWith(new byte[]{137,80,78,71,13,10,26,10}) &&
            !bytes.AsSpan().StartsWith(new byte[]{255,216,255}))throw new ReadFailure("unsupported_file");
        return bytes;
    }
}
