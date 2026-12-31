using Hjg.Pngcs;
using SceneTrove.Kernel;
using SceneTrove.Modules.Catalog.Contracts;
using SceneTrove.Modules.Preview.Application;
using SceneTrove.Modules.Preview.Contracts;

namespace SceneTrove.Adapters.Textures;

// Evidence always comes from the original channels, never from a viewer, contact sheet or saved cover.
public sealed class ImageInspector(ISourcePixels? pixels) : IImageInspector
{
    public bool Supports(string format)=>format is "PNG" or "JPEG" ||
        pixels!=null && format is "TGA" or "HDR" or "EXR";

    public async Task<FormatObservation> InspectAsync(FormatRequest request,string format,byte[] input,CancellationToken ct)
    {
        if(!Supports(format) || TextureDecoder.Identify(input)!=format) throw new ReadFailure("unsupported_texture");
        var source=await TextureDecoder.DecodeAsync(default,input,ct,pixels).ConfigureAwait(false);
        var info=source.Info;
        ct.ThrowIfCancellationRequested();
        var color=Swatch(source,request.Primary.Sha256,ct);
        byte[]? preview=request.Preview?Thumbnail(source,ct):null;
        return new("ready",format,"image","","","",[null,null,null],null,null,null,null,null,
            info.Width,info.Height,info.Depth,info.Alpha,info.DeclaredSpace,
            [new("channels",format=="HDR"?"RGBE":info.Alpha?"RGBA":"RGB")],[],null,
            request.Preview?info.FloatingPoint?"mapped":"decoded":"not_requested",preview,color,"image.v2");
    }

    public static byte[] Embedded(PixelLayout layout,byte[] rgb,CancellationToken ct)
    {
        if(layout is not {Width:>0 and <=512,Height:>0 and <=512,Depth:8,Alpha:false,Layout:"rgb8"} ||
            rgb.Length!=layout.Width*layout.Height*3) throw new ReadFailure("invalid_format_response");
        using var stream=new MemoryStream();
        var writer=new PngWriter(stream,new ImageInfo(layout.Width,layout.Height,8,false));
        var row=new byte[layout.Width*3];
        for(int y=0;y<layout.Height;y++)
        {
            ct.ThrowIfCancellationRequested();
            Buffer.BlockCopy(rgb,y*row.Length,row,0,row.Length);
            writer.WriteRowByte(row,y);
        }
        writer.End();
        return stream.ToArray();
    }

    internal static byte[] Thumbnail(TextureRaster image,CancellationToken ct)
    {
        var pass=new TexturePass(SurfaceMode.Color,0,false,1,image.Info.DeclaredSpace=="linear",
            image.Info.FloatingPoint,false,384,0);
        var drawn=TextureRenderer.Render(image,pass,ct);
        using var stream=new MemoryStream();
        var writer=new PngWriter(stream,new ImageInfo(drawn.Width,drawn.Height,8,false));
        var rgb=new byte[drawn.Width*3];
        for(int y=0;y<drawn.Height;y++)
        {
            ct.ThrowIfCancellationRequested();
            for(int x=0;x<drawn.Width;x++)
                drawn.Rgba.AsSpan((x+y*drawn.Width)*4,3).CopyTo(rgb.AsSpan(x*3));
            writer.WriteRowByte(rgb,y);
        }
        writer.End();
        return stream.ToArray();
    }

    static ImageSwatch? Swatch(TextureRaster image,string fingerprint,CancellationToken ct)
    {
        if (image.Info.FloatingPoint || image.Info.DeclaredSpace=="profile") return null;
        const int samples=256;
        int w=Math.Min(samples,image.Width),h=Math.Min(samples,image.Height);
        var bins=new Dictionary<int,(long Weight,long R,long G,long B)>();
        bool linear=image.Info.DeclaredSpace=="linear";
        int Channel(float raw)
        {
            double x=Math.Clamp(raw,0,1);
            if (linear) x=x<=0.0031308?12.92*x:1.055*Math.Pow(x,1/2.4)-.055;
            return Math.Clamp((int)(x*255+.5),0,255);
        }
        for(int y=0;y<h;y++)
        {
            ct.ThrowIfCancellationRequested();
            for(int x=0;x<w;x++)
            {
                var p=image.At((x*2+1)*image.Width/(w*2),(y*2+1)*image.Height/(h*2));
                int weight=(int)(Math.Clamp(p.W,0,1)*255+.5f);
                if(weight==0) continue;
                int r=Channel(p.X),g=Channel(p.Y),b=Channel(p.Z);
                int key=(r>>4)*256+(g>>4)*16+(b>>4);
                var bin=bins.GetValueOrDefault(key);
                bins[key]=(bin.Weight+weight,bin.R+r*weight,bin.G+g*weight,bin.B+b*weight);
            }
        }
        if(bins.Count==0) return null;
        var best=bins.OrderByDescending(pair=>pair.Value.Weight).ThenBy(pair=>pair.Key).First().Value;
        int Mean(long sum)=>(int)((sum+best.Weight/2)/best.Weight);
        int red=Mean(best.R),green=Mean(best.G),blue=Mean(best.B);
        return new($"#{red:X2}{green:X2}{blue:X2}",Family(red,green,blue),image.Info.DeclaredSpace,
            "alpha-grid256-rgb4.v1",fingerprint);
    }

    static string Family(int r,int g,int b)
    {
        int max=Math.Max(r,Math.Max(g,b)),min=Math.Min(r,Math.Min(g,b)),range=max-min;
        if (max<32) return "black";
        if (range<Math.Max(16,max*.14)) return min>222?"white":"gray";
        double hue=60d*(max==r?(double)(g-b)/range:max==g?2d+(double)(b-r)/range:4d+(double)(r-g)/range);
        if(hue<0) hue+=360;
        if(hue is >=12 and <51 && max<184) return "brown";
        return hue switch
        {
            <15 or >=345=>"red",<45=>"orange",<68=>"yellow",<164=>"green",<195=>"cyan",
            <253=>"blue",<300=>"purple",_=>"pink"
        };
    }
}
