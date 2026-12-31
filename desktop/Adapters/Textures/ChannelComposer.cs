using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Hjg.Pngcs;
using Hjg.Pngcs.Chunks;
using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;
using SceneTrove.Modules.Catalog.Contracts;
using TinyEXR;

namespace SceneTrove.Adapters.Textures;

// Share the same source decoders with inspection and the pixel picker. No disk paths or gamma conversion.
public static class ChannelComposer
{
    public static async Task<FormatChannelOutput> ComposeAsync(FormatChannelRequest plan,
        Func<FormatFile,CancellationToken,Task<byte[]>> read, ISourcePixels reader,CancellationToken ct)
    {
        var channels=plan.Channels;
        int first=-1,depth=8;
        bool alpha=channels[3].Mode!="drop";
        int planes=alpha?4:3;
        var images=new TextureRaster[plan.Inputs.Length];
        int budget=16_777_216;
        for(int i=0;i<4;i++)
        {
            var spec=channels[i];
            if(spec.Mode!="read")
            {
                if(spec.Pick!=0 || spec.Component!=0 || spec.Mode=="drop" && i!=3)
                    throw new ReadFailure("invalid_input");
                continue;
            }
            if((uint)spec.Pick>=images.Length || (uint)spec.Component>=4)
                throw new ReadFailure("missingChannel");
            if(first<0)first=spec.Pick;
        }
        if(first<0 || channels.Where(x=>x.Mode=="read").Select(x=>x.Pick).Distinct().Count()!=images.Length)
            throw new ReadFailure("invalid_input");
        foreach(var pick in channels.Where(x=>x.Mode=="read").Select(x=>x.Pick).Distinct())
        {
            var file=plan.Inputs[pick];
            var raw=await read(file,ct).ConfigureAwait(false);
            var image=images[pick]=await TextureDecoder.DecodeAsync(default,raw,ct,reader).ConfigureAwait(false);
            string ext=Path.GetExtension(file.Key)[1..].ToUpperInvariant();
            if((ext=="JPG"?"JPEG":ext)!=image.Info.Format)throw new ReadFailure("notImage");
            if((budget-=checked(image.Width*image.Height))<0)throw new ReadFailure("budget");
            if(!plan.Resize && (images[first].Width!=image.Width || images[first].Height!=image.Height))
                throw new ReadFailure("sizeMismatch");
            if(!image.Info.Alpha && channels.Any(c=>c.Mode=="read" && c.Pick==pick && c.Component==3))
                throw new ReadFailure("missingChannel");
            depth=Math.Max(depth,image.Info.FloatingPoint?32:image.Info.Depth);
        }
        var source=images[first];
        int w=source.Width,h=source.Height;
        if(Math.Max(w,h)>plan.MaxEdge)throw new ReadFailure("edgeLimit");
        if(w*h>6*1024*1024 || (long)w*h*planes*(depth/8)>47<<20)throw new ReadFailure("budget");
        int[] order=plan.Layout switch {"RMA"=>[1,2,0,3],"MRA"=>[2,1,0,3],_=>[0,1,2,3]};
        float Sample(int x,int y,int component)
        {
            var c=channels[component];
            float v=c.Mode=="zero"?0:1;
            if(c.Mode=="read")
            {
                var src=images[c.Pick];
                v=src.At((2*x+1)*src.Width/(2*w),(2*y+1)*src.Height/(2*h))[c.Component];
            }
            if(component==1 && plan.InvertGloss)
            {
                if(v is <0 or >1) throw new ReadFailure("range");
                v=1-v;
            }
            return v;
        }
        byte[] encoded;
        if(depth==32)
        {
            var bounds=new Box2i(0,0,w-1,h-1);
            List<Channel> fields=[];
            List<ChannelBuffer> buffers=[];
            for(int n=planes-1;n>=0;n--)
            {
                string name="RGBA"[n].ToString();
                var values=new float[w*h];
                for(int y=0;y<h;y++)
                {
                    ct.ThrowIfCancellationRequested();
                    for(int x=0;x<w;x++)values[y*w+x]=Sample(x,y,order[n]);
                }
                fields.Add(new(name,PixelType.Float));
                buffers.Add(new(name,PixelType.Float,MemoryMarshal.AsBytes(values.AsSpan())));
            }
            var header=new Header(PartType.Scanline,bounds,fields,Compression.None);
            var result=ExrFile.SaveToMemory(new Image([new Part(header,[new FlatLevel(0,0,bounds,buffers)],isComplete:true)]));
            if(!result.IsSuccess || result.Value==null)throw new ReadFailure("invalid_preview");
            encoded=result.Value;
        }
        else
        {
            using var stream=new MemoryStream();
            var info=new ImageInfo(w,h,depth,alpha);
            var writer=new PngWriter(stream,info){ShouldCloseStream=false};
            var gamma=new PngChunkGAMA(info);
            gamma.SetGamma(1);
            writer.GetMetadata().QueueChunk(gamma);
            int[] row=new int[w*planes];
            int max=(1<<depth)-1;
            for(int y=0;y<h;y++)
            {
                ct.ThrowIfCancellationRequested();
                for(int x=0;x<w;x++)
                for(int n=0;n<planes;n++)
                    row[x*planes+n]=(int)MathF.Round(Sample(x,y,order[n])*max,MidpointRounding.AwayFromZero);
                writer.WriteRowInt(row,y);
            }
            writer.End();
            encoded=stream.ToArray();
        }
        if(encoded.Length>48<<20)throw new ReadFailure("budget");
        var check=await TextureDecoder.DecodeAsync(default,encoded,ct,reader).ConfigureAwait(false);
        if(check.Width!=w || check.Height!=h || check.Info.Depth!=depth || check.Info.Alpha!=alpha)
            throw new ReadFailure("invalid_preview");
        string note=$"{plan.Layout} {w}x{h} {depth}bit {(plan.InvertGloss?"1-G":"G")} {(plan.Resize?"nearest":"exact")} "+
            string.Join(" / ",channels.Select(c=>c.Mode switch {"zero"=>"0","one"=>"1","drop"=>"drop",
                _=>$"#{c.Pick+1}.{"RGBA"[c.Component]}"}));
        return new(depth==32?"exr":"png",Convert.ToHexStringLower(SHA256.HashData(encoded)),encoded,
            ImageInspector.Thumbnail(source,ct),ImageInspector.Thumbnail(check,ct),note);
    }
}
