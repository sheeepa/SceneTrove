using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using SceneTrove.Kernel;
using SceneTrove.Modules.Catalog.Contracts;

namespace SceneTrove.Adapters.Formats;

// Only the caller-supplied evidence port can return bytes. This adapter never resolves a disk path.
internal static class FormatInputs
{
    internal const int FileLimit = 48 << 20;
    internal const int TotalLimit = 96 << 20;
    internal const int PreviewLimit = 4 << 20;
    internal const int Block = 1 << 20;
    static readonly UTF8Encoding Utf8 = new(false, true);

    internal static bool Key(string? key)
    {
        if (string.IsNullOrEmpty(key) || key.Length > 4096 || key.IndexOfAny(['\\', ':', '?', '#', '*', '"', '<', '>', '|']) >= 0 ||
            key.Any(c => char.IsControl(c) || char.GetUnicodeCategory(c) == UnicodeCategory.Format))
            return false;
        try { if (Utf8.GetByteCount(key) > 4096) return false; }
        catch (EncoderFallbackException) { return false; }
        var segments = key.Split('/');
        return segments.Length <= 128 && segments.All(s => s.Length > 0 && !s.EndsWith(' ') && !s.EndsWith('.'));
    }

    internal static string Format(string key) => key[(key.LastIndexOf('.') + 1)..].ToLowerInvariant() switch
    {
        "uasset" or "umap" => "ue", "fbx" => "FBX", "obj" => "OBJ", "gltf" => "glTF", "glb" => "GLB",
        "mtl" => "MTL", "png" => "PNG", "jpg" or "jpeg" => "JPEG", "tga" => "TGA", "hdr" => "HDR",
        "exr" => "EXR", "bin" => "BIN", _ => ""
    };

    internal static void Check(FormatFile file)
    {
        if (file == null || !Key(file.Key) || file.Bytes < 0 || file.Sha256 is not { Length: 64 } ||
            !file.Sha256.All(char.IsAsciiHexDigit) || file.Key.LastIndexOf('.') <= file.Key.LastIndexOf('/') + 1)
            throw new ReadFailure("invalid_input");
    }

    internal static async Task ReadExactly(IFormatInputs inputs, FormatFile file, long offset, Memory<byte> buffer,
        CancellationToken ct)
    {
        while (!buffer.IsEmpty)
        {
            ct.ThrowIfCancellationRequested();
            var target = buffer[..Math.Min(Block, buffer.Length)];
            int read = await inputs.ReadAsync(file, offset, target, ct).ConfigureAwait(false);
            if (read <= 0 || read > target.Length) throw new ReadFailure("source_changed");
            buffer = buffer[read..];
            offset += read;
        }
    }

    internal static async Task<byte[]> VerifiedAsync(IFormatInputs inputs, FormatFile file, CancellationToken ct)
    {
        Check(file);
        if (file.Bytes > FileLimit) throw new ReadFailure("budget");
        byte[] data = new byte[(int)file.Bytes];
        await ReadExactly(inputs, file, 0, data, ct).ConfigureAwait(false);
        if (!SHA256.HashData(data).AsSpan().SequenceEqual(Convert.FromHexString(file.Sha256)))
            throw new ReadFailure("source_changed");
        return data;
    }

    // Large UE packages stay outside the pipe. Verify the full input once and bind
    // subsequent bounded table requests to the matching one-MiB chunks.
    internal sealed class PackageRanges(FormatFile file, IFormatInputs inputs)
    {
        readonly List<byte[]> blocks = [];
        int remaining = TotalLimit;

        internal async Task VerifyAsync(CancellationToken ct)
        {
            using var digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var block = new byte[Block];
            for (long offset = 0; offset < file.Bytes;)
            {
                var bytes = block.AsMemory(0, (int)Math.Min(Block, file.Bytes - offset));
                await ReadExactly(inputs, file, offset, bytes, ct).ConfigureAwait(false);
                digest.AppendData(bytes.Span);
                blocks.Add(SHA256.HashData(bytes.Span));
                offset += bytes.Length;
            }
            if (!digest.GetHashAndReset().AsSpan().SequenceEqual(Convert.FromHexString(file.Sha256)))
                throw new ReadFailure("source_changed");
        }

        internal async Task<byte[]> RangeAsync(long offset, int count, CancellationToken ct)
        {
            if (offset < 0 || count is < 0 or > (8 << 20) || offset > file.Bytes - count || count > remaining)
                throw new ReadFailure("invalid_format_response");
            remaining -= count;
            var data = new byte[count];
            var block = new byte[Block];
            for (int written = 0; written < count;)
            {
                long start = offset - offset % Block;
                var bytes = block.AsMemory(0, (int)Math.Min(Block, file.Bytes - start));
                await ReadExactly(inputs, file, start, bytes, ct).ConfigureAwait(false);
                if (!SHA256.HashData(bytes.Span).AsSpan().SequenceEqual(blocks[checked((int)(start / Block))]))
                    throw new ReadFailure("source_changed");
                int local = (int)(offset - start);
                int take = Math.Min(count - written, bytes.Length - local);
                bytes.Slice(local, take).CopyTo(data.AsMemory(written));
                written += take;
                offset += take;
            }
            return data;
        }
    }
}
