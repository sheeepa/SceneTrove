using System.Buffers.Binary;
using System.IO.Compression;
using System.IO.Hashing;
using Hjg.Pngcs;
using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;

namespace SceneTrove.Adapters.Textures;

// The codec handles row filtering. Check framing and the expanded byte limit separately.
internal static class TexturePng16
{
    internal static void Validate(ReadOnlySpan<byte> bytes,CancellationToken ct)
    {
        bool data=false,afterData=false;
        int offset=8;
        for(int i=0;i<4096 && bytes.Length-offset>=12;i++)
        {
            ct.ThrowIfCancellationRequested();
            var part=bytes[offset..];
            int size=BinaryPrimitives.ReadInt32BigEndian(part);
            if (size<0 || size>part.Length-12 || Crc32.HashToUInt32(part.Slice(4,size+4))!=
                BinaryPrimitives.ReadUInt32BigEndian(part[(size+8)..])) throw new ReadFailure("invalid_preview");
            var code=part.Slice(4,4);
            if (i==0 && (size!=13 || !code.SequenceEqual("IHDR"u8)) || i>0 && code.SequenceEqual("IHDR"u8))
                throw new ReadFailure("invalid_preview");
            if (code.SequenceEqual("IDAT"u8))
            {
                if(afterData) throw new ReadFailure("invalid_preview");
                data=true;
            }
            else if(code.SequenceEqual("IEND"u8))
            {
                if(!data || size!=0 || part.Length!=12) throw new ReadFailure("invalid_preview");
                return;
            }
            else
            {
                if(data) afterData=true;
                if(code.SequenceEqual("acTL"u8) || bytes[24]==16 && i>0 &&
                    (code[0] is >=65 and <=90 || code.SequenceEqual("tRNS"u8))) throw new ReadFailure("unsupported_texture");
            }
            offset+=size+12;
        }
        throw new ReadFailure("invalid_preview");
    }

    static void CheckInflated(byte[] bytes,int size,CancellationToken ct)
    {
        using var packed=new MemoryStream();
        for(int offset=8;offset<=bytes.Length-12;)
        {
            int count=BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(offset));
            if(bytes.AsSpan(offset+4,4).SequenceEqual("IDAT"u8)) packed.Write(bytes,offset+8,count);
            offset+=count+12;
        }
        packed.Position=0;
        using var zlib=new ZLibStream(packed,CompressionMode.Decompress);
        Span<byte> buffer=stackalloc byte[8192];
        while(size>0)
        {
            ct.ThrowIfCancellationRequested();
            int count=zlib.Read(buffer[..Math.Min(size,buffer.Length)]);
            if(count==0) throw new ReadFailure("invalid_preview");
            size-=count;
        }
        if(zlib.ReadByte()!=-1) throw new ReadFailure("invalid_preview");
    }

    public static TextureRaster Decode(byte[] bytes,TextureInfo info,CancellationToken ct)
    {
        int channels=bytes[25] switch {0=>1,2=>3,4=>2,6=>4,_=>0};
        if (channels==0 || bytes[26]!=0 || bytes[27]!=0 || bytes[28]!=0)
            throw new ReadFailure("unsupported_texture");
        try
        {
            CheckInflated(bytes,checked((info.Width*channels*2+1)*info.Height),ct);
            using var stream=new MemoryStream(bytes,false);
            var reader=new PngReader(stream)
            {
                ShouldCloseStream=false,MaxBytesMetadata=65536,MaxTotalBytesRead=bytes.Length,SkipChunkMaxSize=65536
            };
            if (reader.ImgInfo.Cols!=info.Width || reader.ImgInfo.Rows!=info.Height ||
                reader.ImgInfo.BitDepth!=16 || reader.ImgInfo.Channels!=channels || reader.IsInterlaced())
                throw new ReadFailure("invalid_preview");
            var rgba=new byte[checked(info.Width*info.Height*8)];
            var dest=System.Runtime.InteropServices.MemoryMarshal.Cast<byte,ushort>(rgba.AsSpan());
            int[] row=new int[checked(info.Width*channels)];
            int n=0;
            for(int y=0;y<info.Height;y++)
            {
                ct.ThrowIfCancellationRequested();
                row=reader.ReadRowInt(row,y);
                for(int i=0;i<row.Length;i+=channels)
                {
                    dest[n++]=checked((ushort)row[i]);
                    dest[n++]=checked((ushort)row[channels>=3?i+1:i]);
                    dest[n++]=checked((ushort)row[channels>=3?i+2:i]);
                    dest[n++]=info.Alpha?checked((ushort)row[i+channels-1]):ushort.MaxValue;
                }
            }
            reader.End();
            if (n!=dest.Length) throw new ReadFailure("invalid_preview");
            return new(info,rgba);
        }
        catch(Exception ex) when(ex is not (OperationCanceledException or OutOfMemoryException or ReadFailure))
        { throw new ReadFailure("invalid_preview"); }
    }
}
