using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Text;
using StbImageSharp;
using TinyEXR;

namespace SceneTrove.SceneWorker;

internal sealed record PixelLayout(int Width,int Height,int Depth,bool Alpha,string Space,string Layout);
internal sealed record SourcePixels(PixelLayout Layout,byte[] Bytes)
{
    static void Budget(int width,int height,int stride)
    {
        if (width is <1 or >16384 || height is <1 or >16384 || (long)width*height>6*1024*1024 ||
            (long)height*(16+width*stride)>47L<<20) throw new OverflowException();
    }

    public static SourcePixels Decode(string key,byte[] file)=>key switch
    {
        "selected.tga"=>Targa(file),
        "selected.hdr"=>Radiance(file),
        "selected.exr"=>OpenExr(file),
        _=>throw new NotSupportedException()
    };

    // Stb accepts some short reads by padding zeroes. Check packet extents before calling the codec.
    static SourcePixels Targa(byte[] file)
    {
        if(file.Length<18 || file[1]!=0 || file[2] is not (2 or 3 or 10 or 11) ||
            (file[17]&0xd0)!=0 || (file[17]&15) is not (0 or 8)) throw new NotSupportedException();
        int depth=file[16];
        if ((file[2] is 3 or 11 ? depth!=8 : depth is not (24 or 32)) ||
            depth!=32 && (file[17]&15)!=0) throw new NotSupportedException();
        int width=BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(12));
        int height=BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(14));
        Budget(width,height,4);
        int offset=18+file[0],count=width*height,remaining=count;
        if (file[2]>=10)
        {
            while(remaining>0)
            {
                if(offset>=file.Length) throw new InvalidDataException();
                byte flag=file[offset++];
                int run=1+(flag&127);
                if(run>remaining) throw new InvalidDataException();
                offset+=((flag&128)==0?run:1)*(depth/8);
                remaining-=run;
            }
        }
        else offset+=count*(depth/8);
        if (offset>file.Length) throw new InvalidDataException();
        var data=ImageResult.FromMemory(file,ColorComponents.RedGreenBlueAlpha);
        if (data.Width!=width || data.Height!=height || data.Data.Length!=count*4) throw new InvalidDataException();
        return new(new(width,height,8,depth==32,"unknown","rgba8"),data.Data);
    }

    static SourcePixels Radiance(byte[] file)
    {
        int cursor=0;
        string Line()
        {
            int end=Array.IndexOf(file,(byte)10,cursor,Math.Min(4096,file.Length-cursor));
            if (end<cursor || end>65536) throw new InvalidDataException();
            var text=Encoding.ASCII.GetString(file,cursor,end-cursor).TrimEnd('\r');
            cursor=end+1;
            return text;
        }
        if(Line() is not ("#?RADIANCE" or "#?RGBE")) throw new NotSupportedException();
        bool format=false;
        for(int i=0;i<512;i++)
        {
            string line=Line();
            if(line.Length==0) break;
            if (line.StartsWith("FORMAT=",StringComparison.Ordinal))
            {
                if (format || line!="FORMAT=32-bit_rle_rgbe") throw new NotSupportedException();
                format=true;
            }
        }
        if (!format || Line().Split(' ',StringSplitOptions.RemoveEmptyEntries) is not ["-Y",var h,"+X",var w] ||
            !int.TryParse(h,out int height) || !int.TryParse(w,out int width)) throw new NotSupportedException();
        Budget(width,height,12);
        if (width is >=8 and <32768 && file.Length-cursor>=4 && file[cursor]==2 && file[cursor+1]==2 &&
            file[cursor+2]<128)
        {
            for(int y=0;y<height;y++)
            {
                if(file.Length-cursor<4 || file[cursor]!=2 || file[cursor+1]!=2 ||
                    BinaryPrimitives.ReadUInt16BigEndian(file.AsSpan(cursor+2))!=width) throw new InvalidDataException();
                cursor+=4;
                for(int channel=0;channel<4;channel++)
                {
                    int left=width;
                    while(left>0)
                    {
                        if(cursor>=file.Length) throw new InvalidDataException();
                        int flag=file[cursor++], span=flag>128?flag-128:flag;
                        if(span<1 || span>left) throw new InvalidDataException();
                        cursor+=flag>128?1:span;
                        left-=span;
                    }
                }
            }
        }
        else cursor+=width*height*4;
        if(cursor!=file.Length) throw new InvalidDataException();
        var result=ImageResultFloat.FromMemory(file,ColorComponents.RedGreenBlue);
        if (result.Width!=width || result.Height!=height || result.Data.Length!=width*height*3 ||
            result.Data.Any(n=>!float.IsFinite(n))) throw new InvalidDataException();
        return new(new(width,height,32,false,"linear","rgb32f"),MemoryMarshal.AsBytes(result.Data.AsSpan()).ToArray());
    }

    static SourcePixels OpenExr(byte[] file)
    {
        if(!BitConverter.IsLittleEndian) throw new NotSupportedException();
        var options=new ReaderOptions(new ReaderLimits(maximumDimension:16384,maximumParts:1,
            maximumHeaderByteCount:1<<20,maximumAttributeByteCount:512<<10,maximumTotalAttributeByteCount:1<<20,
            maximumAttributesPerPart:512,maximumTotalAttributes:512,maximumChannelsPerPart:4,
            maximumBlocksPerPart:16384,maximumTotalBlocks:16384,maximumOffsetTableByteCount:1<<20,
            maximumCompressedBlockByteCount:48<<20,maximumUncompressedBlockByteCount:48<<20,
            maximumMaterializedByteCount:96<<20,maximumDeepSampleCount:1,maximumFileByteCount:48<<20));
        using var reader=ExrReader.OpenMemory(file,options);
        if(!reader.ParseHeader().IsSuccess || reader.NumParts!=1) throw new InvalidDataException();
        var head=reader.GetHeader(0);
        if(head.PartType!=PartType.Scanline || head.Channels.Count is not (3 or 4) ||
            head.Channels.Any(c=>c.XSampling!=1 || c.YSampling!=1 || c.PixelType is not (PixelType.Half or PixelType.Float)) ||
            head.Channels.Select(c=>c.PixelType).Distinct().Count()!=1) throw new NotSupportedException();
        string names=head.Channels.Count==4?"RGBA":"RGB";
        if(!head.Channels.Select(c=>c.Name).ToHashSet().SetEquals(names.Select(ch=>ch.ToString())))
            throw new NotSupportedException();
        int width=checked((int)head.DataWindow.Width),height=checked((int)head.DataWindow.Height);
        Budget(width,height,4*names.Length);
        var read=ExrFile.LoadFromMemory(file,options);
        if(!read.IsSuccess || read.Value is not {} image || image.Parts.Count!=1) throw new InvalidDataException();
        var level=image.Parts[0].GetLevel(0,0);
        if(level.Width!=width || level.Height!=height) throw new InvalidDataException();
        int depth=head.Channels[0].PixelType==PixelType.Float?32:16;
        byte[] result=new byte[width*height*4*names.Length];
        Span<float> target=MemoryMarshal.Cast<byte,float>(result.AsSpan());
        for(int channel=0;channel<names.Length;channel++)
        {
            var plane=level.GetChannel(names[channel].ToString());
            if (plane.SampleCount!=width*height || plane.PixelType!=head.Channels[0].PixelType ||
                plane.Data.Length!=width*height*(depth/8)) throw new InvalidDataException();
            var raw=plane.Data;
            for(int i=0;i<width*height;i++)
            {
                float value=depth==16?(float)BinaryPrimitives.ReadHalfLittleEndian(raw[(i*2)..]):
                    BinaryPrimitives.ReadSingleLittleEndian(raw[(i*4)..]);
                if(!float.IsFinite(value)) throw new InvalidDataException();
                target[i*names.Length+channel]=value;
            }
        }
        return new(new(width,height,depth,names.Length==4,"linear",names.Length==4?"rgba32f":"rgb32f"),result);
    }
}
