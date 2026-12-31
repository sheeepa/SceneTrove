using SceneTrove.Kernel;
using SceneTrove.Modules.Preview.Domain;
using SkiaSharp;

namespace SceneTrove.Adapters.Textures;

public static class ModelArtwork
{
    public static byte[] Encode(int[] bgra,int edge)
    {
        if (bgra.Length!=edge*edge || edge is <64 or >1024) throw new ReadFailure("invalid_input");
        byte[] bytes=new byte[bgra.Length*4];
        Buffer.BlockCopy(bgra,0,bytes,0,bytes.Length);
        using var image=SKImage.FromPixelCopy(new SKImageInfo(edge,edge,SKColorType.Bgra8888,SKAlphaType.Opaque),bytes);
        using var output=image.Encode(SKEncodedImageFormat.Png,100) ?? throw new ReadFailure("invalid_preview");
        var png=output.ToArray();
        if (PreviewBudget.Validate(png,false) is {} error) throw new ReadFailure(error);
        return png;
    }
}
