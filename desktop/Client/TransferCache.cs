using System.Security.Cryptography;
using Shijing.Contracts;

namespace Shijing.Client;

// Each verified block is immutable. Never append to a file from an earlier process.
// Only validated contiguous blocks count towards a Range request.
internal sealed class TransferCache
{
    readonly string root;
    readonly string target;
    readonly ArchivePin pin;
    readonly string[] hashes;
    public TransferCache(string cache,ArchivePin pin,Split? piece=null)
    {
        this.pin=pin;
        hashes=piece?.Blocks??PackBlocks.Digests(pin.Role);
        if((pin.Bytes+PackBlocks.Width-1)/PackBlocks.Width!=hashes.Length)throw new InvalidDataException();
        target=piece==null?pin.Cached(cache):Path.Combine(cache,pin.Sha256,piece.Name);
        root=Path.GetDirectoryName(target)!;
        LocalPaths.ValidateLocal(root);
    }

    public FileStream Lock()
    {
        Directory.CreateDirectory(root);
        LocalPaths.ValidateLocal(root);
        var path=Path.Combine(root,"download.lock");
        LocalPaths.ValidateLocal(path);
        if(new FileInfo(path).LinkTarget!=null)throw new InvalidDataException();
        var lease=new FileStream(path,FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
        if(lease.Length==0)return lease;
        lease.Dispose();
        throw new IOException();
    }

    string Part(int i)=>Path.Combine(root,hashes[i]+"-"+i+".part");
    int Count(int i)=>(int)Math.Min(pin.Bytes-(long)i*PackBlocks.Width,PackBlocks.Width);
    string Temporary()=>Path.Combine(root,Guid.NewGuid().ToString("N")+".pending");
    public bool Complete=>KnownSize(target)==pin.Bytes;
    static long KnownSize(string path)
    {
        var file=new FileInfo(path);
        if(!file.Exists)return 0;
        if(file.LinkTarget!=null || file.Attributes.HasFlag(FileAttributes.ReparsePoint))throw new InvalidDataException();
        return file.Length;
    }
    public long Staged()
    {
        long total=0;
        for(int i=0;i<hashes.Length && KnownSize(Part(i))==Count(i);i++)total+=Count(i);
        return total;
    }

    bool Matches(ReadOnlySpan<byte> bytes,int i)=>bytes.Length==Count(i) &&
        Convert.ToHexString(SHA256.HashData(bytes)).Equals(hashes[i],StringComparison.OrdinalIgnoreCase);

    bool ReadBlock(int i,byte[] buffer)
    {
        if(KnownSize(Part(i))!=Count(i))return false;
        using var input=ComponentPackage.ReadFile(Part(i));
        if(input.Length!=Count(i))return false;
        var span=buffer.AsSpan(0,Count(i));
        input.ReadExactly(span);
        return Matches(span,i);
    }

    public long Resume(byte[] buffer,CancellationToken token)
    {
        long total=0;
        for(int i=0;i<hashes.Length;i++)
        {
            token.ThrowIfCancellationRequested();
            if(!ReadBlock(i,buffer))break;
            total+=Count(i);
        }
        return total;
    }

    // A transfer owns only the named block/pack slot in this account's cache.
    // Preserve damaged bytes separately, never overwrite a link or unknown file.
    void Publish(string temp,string path)
    {
        LocalPaths.ValidateLocal(root);
        if(File.Exists(path))
        {
            if(KnownSize(path)==0)throw new InvalidDataException();
            File.Move(path,Path.Combine(root,Guid.NewGuid().ToString("N")+".damaged"));
        }
        File.Move(temp,path);
    }
    public void Accept(int i,ReadOnlySpan<byte> data,bool alreadyPresent)
    {
        if(i>=hashes.Length || i<0 || !Matches(data,i))throw new InvalidDataException();
        if(alreadyPresent)return;
        LocalPaths.ValidateLocal(root);
        var temp=Temporary();
        using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
        {
            output.Write(data);
            output.Flush(true);
        }
        Publish(temp,Part(i));
    }

    public PackFile? Reuse(CancellationToken token)
    {
        if(!Complete)return null;
        using var input=ComponentPackage.ReadFile(target);
        if(input.Length!=pin.Bytes)return null;
        using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer=new byte[1024*1024];
        for(int n;(n=input.Read(buffer))!=0;)
        {
            token.ThrowIfCancellationRequested();
            hash.AppendData(buffer,0,n);
        }
        return Convert.ToHexString(hash.GetHashAndReset()).Equals(pin.Sha256,StringComparison.OrdinalIgnoreCase)
            ?new(pin.Role,target,pin.Bytes):null;
    }

    public void RejectCache(long position,bool archive)
    {
        LocalPaths.ValidateLocal(root);
        var path=archive?target:Part((int)(position/PackBlocks.Width));
        if(KnownSize(path)>0)File.Move(path,Path.Combine(root,Guid.NewGuid().ToString("N")+".damaged"));
    }

    public PackFile Compose(Split[] parts,PackFile[] input,Action<long> report,CancellationToken token)
    {
        var temp=Temporary();
        bool created=false;
        try
        {
            using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            {
                created=true;
                using var runtime=ComponentPackage.ReadFile(input[0].Path);
                using var total=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                var buffer=new byte[1024*1024];
                void Copy(Stream source,long size)
                {
                    if(size<0)throw new InvalidDataException();
                    while(size>0)
                    {
                        token.ThrowIfCancellationRequested();
                        int count=(int)Math.Min(size,buffer.Length);
                        source.ReadExactly(buffer.AsSpan(0,count));
                        output.Write(buffer,0,count);
                        total.AppendData(buffer,0,count);
                        size-=count;
                        report(output.Position);
                    }
                }
                for(int i=1;i<parts.Length;i++)
                {
                    if(parts[i].Offset==-1)
                    {
                        // Exact, pinned wheel member spans. No dependency installation or script execution.
                        using var wheel=ComponentPackage.ReadFile(input[i].Path);
                        if(pin.Role!="Search" || i!=parts.Length-1 || wheel.Length!=parts[i].Bytes)
                            throw new InvalidDataException();
                        Copy(runtime,1544321951L-output.Position);
                        wheel.Position=88;
                        Copy(wheel,687519);
                        Copy(runtime,1545009565L-output.Position);
                        wheel.Position=2090582;
                        Copy(wheel,19146);
                        continue;
                    }
                    Copy(runtime,parts[i].Offset-output.Position);
                    using var model=ComponentPackage.ReadFile(input[i].Path);
                    if(model.Length!=parts[i].Bytes)throw new InvalidDataException();
                    Copy(model,model.Length);
                }
                Copy(runtime,runtime.Length-runtime.Position);
                if(output.Length!=pin.Bytes || !Convert.ToHexString(total.GetHashAndReset()).Equals(
                    pin.Sha256,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException();
                output.Flush(true);
            }
            token.ThrowIfCancellationRequested();
            Publish(temp,target);
            created=false;
            return new(pin.Role,target,pin.Bytes);
        }
        finally
        {
            if(created)
            {
                LocalPaths.ValidateLocal(root);
                if(new FileInfo(temp).LinkTarget==null)File.Delete(temp);
            }
        }
    }

    public PackFile Finish(byte[] buffer,Action<long> report,CancellationToken token)
    {
        LocalPaths.ValidateLocal(root);
        var temp=Temporary();
        using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        bool created=false;
        try
        {
            using(var file=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            {
                created=true;
                for(int i=0;i<hashes.Length;i++)
                {
                    token.ThrowIfCancellationRequested();
                    if(!ReadBlock(i,buffer))throw new InvalidDataException();
                    file.Write(buffer,0,Count(i));
                    hash.AppendData(buffer,0,Count(i));
                    report(file.Position);
                }
                if(file.Length!=pin.Bytes || !Convert.ToHexString(hash.GetHashAndReset()).Equals(
                    pin.Sha256,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException();
                file.Flush(true);
            }
            token.ThrowIfCancellationRequested();
            Publish(temp,target);
            created=false;
        }
        finally
        {
            if(created)
            {
                LocalPaths.ValidateLocal(root);
                if(new FileInfo(temp).LinkTarget==null)File.Delete(temp);
            }
        }
        // Only the blocks read and checked above, inside this operation's exclusive lease.
        for(int i=0;i<hashes.Length;i++)
        {
            LocalPaths.ValidateLocal(root);
            if(KnownSize(Part(i))==Count(i))File.Delete(Part(i));
        }
        return new(pin.Role,target,pin.Bytes);
    }

    public long Clear(CancellationToken token)
    {
        long removed=0;
        if(Reuse(token)!=null)
        {
            LocalPaths.ValidateLocal(root);
            File.Delete(target);
            removed+=pin.Bytes;
        }
        var buffer=new byte[PackBlocks.Width];
        for(int i=0;i<hashes.Length;i++)
        {
            token.ThrowIfCancellationRequested();
            LocalPaths.ValidateLocal(root);
            if(!ReadBlock(i,buffer))continue;
            File.Delete(Part(i));
            removed+=Count(i);
        }
        return removed;
    }
}
