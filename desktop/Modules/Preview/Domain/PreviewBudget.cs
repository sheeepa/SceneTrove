using System.Buffers.Binary;

namespace SceneTrove.Modules.Preview.Domain;

public static class PreviewBudget
{
    public static string? Validate(ReadOnlySpan<byte> png, bool remote)
    {
        if (png.Length == 0) return "no_preview";
        if (png.Length < 33 || !png.StartsWith(new byte[] {137, 80, 78, 71, 13, 10, 26, 10}) ||
            !png.Slice(12,4).SequenceEqual("IHDR"u8)) return "invalid_preview";
        uint edge = remote ? 512u : 2048u;
        var width = BinaryPrimitives.ReadUInt32BigEndian(png[16..]);
        var height = BinaryPrimitives.ReadUInt32BigEndian(png[20..]);
        return width == 0 || height == 0 || width > edge || height > edge ||
            png.Length > (remote ? 512 * 1024 : 8 * 1024 * 1024) ? "preview_too_large" : null;
    }
}
