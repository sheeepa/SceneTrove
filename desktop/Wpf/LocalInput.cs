using System.IO;
using System.Security.Cryptography;
using System.Windows.Media.Imaging;

namespace Shijing.Wpf;

/// Only created by the foreground file chooser. No directory enumeration or recent-file registration.
internal sealed class LocalInput
{
    readonly string filename;
    readonly long length,modified,created;
    byte[]? fingerprint;

    LocalInput(FileInfo f)
    {
        filename=f.FullName;
        length=f.Length;
        modified=f.LastWriteTimeUtc.Ticks;
        created=f.CreationTimeUtc.Ticks;
    }
    static FileInfo Inspect(string path)
    {
        if(!Path.IsPathFullyQualified(path) || !Path.IsPathRooted(path) || path.Length<4 || !char.IsAsciiLetter(path[0])
            || path[1]!=':' || path.AsSpan(2).Contains(':') || new DriveInfo(path[..3]).DriveType is not (DriveType.Fixed or DriveType.Removable))
            throw new InvalidDataException();
        var f=new FileInfo(path);
        const FileAttributes deny=FileAttributes.ReparsePoint|FileAttributes.Offline|(FileAttributes)0x440000;
        for(var parent=f.Directory;parent!=null;parent=parent.Parent)
            if(!parent.Exists || (parent.Attributes&deny)!=0)throw new InvalidDataException();
        if(!f.Exists || (f.Attributes&deny)!=0 || f.Length is <=0 or >8*1024*1024)
            throw new InvalidDataException();
        return f;
    }
    public static LocalInput Select(string path)=>new(Inspect(path));
    public bool Current()
    {
        try{
            var f=Inspect(filename);
            return f.Length==length && f.LastWriteTimeUtc.Ticks==modified && f.CreationTimeUtc.Ticks==created;
        }
        catch(Exception){return false;}
    }
    public async Task<byte[]> ReadAsync(CancellationToken ct)
    {
        if(!Current())throw new IOException();
        await using var file=new FileStream(filename,FileMode.Open,FileAccess.Read,FileShare.Read,65536,true);
        if(file.Length!=length)throw new InvalidDataException();
        byte[] data=new byte[checked((int)length)];
        try
        {
            await file.ReadExactlyAsync(data,ct).ConfigureAwait(false);
            var hash=SHA256.HashData(data);
            if(!Current() || (fingerprint!=null && !fingerprint.AsSpan().SequenceEqual(hash)))throw new IOException();
            fingerprint=hash;
            return data;
        }
        catch { Array.Clear(data);throw; }
    }
    public static BitmapSource Preview(byte[] data)
    {
        using var stream=new MemoryStream(data,false);
        const BitmapCreateOptions option=BitmapCreateOptions.IgnoreColorProfile|BitmapCreateOptions.PreservePixelFormat;
        BitmapDecoder decoder=data.AsSpan().StartsWith(new byte[]{137,80,78,71,13,10,26,10})?
            new PngBitmapDecoder(stream,option,BitmapCacheOption.OnDemand):
            data.AsSpan().StartsWith(new byte[]{255,216,255})?new JpegBitmapDecoder(stream,option,BitmapCacheOption.OnDemand):
            throw new InvalidDataException();
        if(decoder.Frames.Count!=1)throw new InvalidDataException();
        var frame=decoder.Frames[0];
        if(frame.PixelWidth is <1 or >2048 || frame.PixelHeight is <1 or >2048)throw new InvalidDataException();
        var image=new WriteableBitmap(frame);
        image.Freeze();
        return image;
    }
}
