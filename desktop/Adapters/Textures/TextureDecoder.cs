using System.Buffers.Binary;
using System.Numerics;
using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;
using SceneTrove.Modules.Catalog.Contracts;
using SceneTrove.Modules.Preview.Application;
using SceneTrove.Modules.Preview.Contracts;
using SkiaSharp;
namespace SceneTrove.Adapters.Textures;

internal sealed class TextureRaster(TextureInfo info, byte[] data) : ITextureSamples
{
    public TextureInfo Info => info;
    public int Width => info.Width;
    public int Height => info.Height;

    public Vector4 At(int x, int y)
    {
        if(info.FloatingPoint)
        {
            int offset=(y*Width+x)*(info.Alpha?16:12);
            float Value(int i)=>BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(offset+i*4));
            return new(Value(0),Value(1),Value(2),info.Alpha?Value(3):1f);
        }
        int position = (y * Width + x) * 4;
        if (info.Depth == 16)
        {
            float Read(int color) => BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(2 * (position + color))) / 65535f;
            return new(Read(0), Read(1), Read(2), Read(3));
        }
        return new Vector4(data[position], data[position + 1], data[position + 2], data[position + 3]) / 255f;
    }
}

internal static class TextureDecoder
{
    internal static string Identify(ReadOnlySpan<byte> data)
    {
        if (data.StartsWith((ReadOnlySpan<byte>)[137,80,78,71,13,10,26,10])) return "PNG";
        if (data.StartsWith((ReadOnlySpan<byte>)[255,216,255])) return "JPEG";
        if (data.StartsWith((ReadOnlySpan<byte>)[118,47,49,1])) return "EXR";
        if (data.StartsWith("#?RADIANCE"u8) || data.StartsWith("#?RGBE"u8)) return "HDR";
        if (data.Length >= 18 && data[1] == 0 && data[2] is 2 or 3 or 10 or 11 && data[16] is 8 or 24 or 32)
            return "TGA";
        throw new ReadFailure("unsupported_texture");
    }

    static (string Space, int Depth, bool Alpha) PngInfo(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < 45 || !bytes.Slice(12, 4).SequenceEqual("IHDR"u8) ||
            !bytes.EndsWith((ReadOnlySpan<byte>)[0,0,0,0,73,69,78,68,174,66,96,130]))
            throw new ReadFailure("invalid_preview");
        bool alpha = bytes[25] is 4 or 6;
        int depth = bytes[24];
        if (depth is not (8 or 16)) throw new ReadFailure("unsupported_texture");
        bool srgb = false, linear = false, profile = false;
        int index = 8;
        for (int i = 0; i < 4096 && index <= bytes.Length - 12; i++)
        {
            int count = BinaryPrimitives.ReadInt32BigEndian(bytes[index..]);
            if (count < 0 || count > bytes.Length - index - 12) throw new ReadFailure("invalid_preview");
            var type = bytes.Slice(index + 4, 4);
            if (type.SequenceEqual("IDAT"u8))
                return (profile ? "profile" : srgb == linear ? "unknown" : linear ? "linear" : "sRGB", depth, alpha);
            if (type.SequenceEqual("acTL"u8)) throw new ReadFailure("unsupported_texture");
            if (type.SequenceEqual("tRNS"u8)) alpha = true;
            if (type.SequenceEqual("sRGB"u8) && count == 1) srgb = true;
            if (type.SequenceEqual("iCCP"u8)) profile = true;
            if (type.SequenceEqual("gAMA"u8) && count == 4 &&
                BinaryPrimitives.ReadInt32BigEndian(bytes[(index + 8)..]) == 100000) linear = true;
            index += count + 12;
        }
        throw new ReadFailure("invalid_preview");
    }

    static string JpegSpace(ReadOnlySpan<byte> data)
    {
        if (!data.EndsWith((ReadOnlySpan<byte>)[255,217])) throw new ReadFailure("invalid_preview");
        int offset = 2;
        for (int i = 0; i < 1024 && offset + 4 <= data.Length; i++)
        {
            if (data[offset] != 255) break;
            byte marker = data[offset + 1];
            if (marker == 0xda) break;
            int count = BinaryPrimitives.ReadUInt16BigEndian(data[(offset + 2)..]);
            if (count < 2 || count > data.Length - offset - 2) throw new ReadFailure("invalid_preview");
            if (marker == 0xe2 && data.Slice(offset + 4, count - 2).StartsWith("ICC_PROFILE\0"u8)) return "profile";
            offset += count + 2;
        }
        return "unknown";
    }

    static TextureRaster Packed(AssetReference asset, byte[] bytes, string type, CancellationToken ct, TextureInfo? identity = null)
    {
        var (space, depth, alpha) = type == "PNG" ? PngInfo(bytes) : (JpegSpace(bytes), 8, false);
        if(type=="PNG") TexturePng16.Validate(bytes,ct);
        using var stream = new MemoryStream(bytes, false);
        using var codec = SKCodec.Create(stream) ?? throw new ReadFailure("invalid_preview");
        int width = codec.Info.Width, height = codec.Info.Height;
        TextureRenderer.Check(width, height);
        if (codec.FrameCount > 1 || codec.EncodedFormat !=
            (type == "PNG" ? SKEncodedImageFormat.Png : SKEncodedImageFormat.Jpeg))
            throw new ReadFailure("unsupported_texture");
        var info = identity ?? new TextureInfo(asset, type, width, height, depth, alpha, space, false);
        if (info.Width != width || info.Height != height || info.Depth != depth || info.Alpha != alpha)
            throw new ReadFailure("invalid_preview");
        if (depth == 16 && (!BitConverter.IsLittleEndian || (long)width * height > 8_388_608))
            throw new ReadFailure("texture_budget");
        if (depth == 16) return TexturePng16.Decode(bytes, info, ct);
        using var bitmap = new SKBitmap(width, height, SKColorType.Rgba8888, alpha ? SKAlphaType.Unpremul : SKAlphaType.Opaque);
        if (codec.GetPixels(bitmap.Info, bitmap.GetPixels()) != SKCodecResult.Success)
            throw new ReadFailure("invalid_preview");
        return new(info, bitmap.Bytes);
    }

    public static async Task<TextureRaster> DecodeAsync(AssetReference asset,byte[] bytes,
        CancellationToken ct,ISourcePixels? reader=null)
    {
        string type = Identify(bytes);
        if (type is "PNG" or "JPEG") return Packed(asset, bytes, type, ct);
        if (reader!=null)
        {
            var frame=await reader.ReadAsync(type,bytes,ct).ConfigureAwait(false);
            var layout=frame.Info;
            TextureRenderer.Check(layout.Width,layout.Height);
            return new(new(asset,type,layout.Width,layout.Height,layout.Depth,layout.Alpha,layout.Space,type!="TGA"),frame.Samples);
        }
        throw new ReadFailure("unsupported_texture");
    }
}
