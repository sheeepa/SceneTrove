using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using SceneTrove.Kernel;

namespace SceneTrove.Adapters.Platform;

// Read by validated key only. No archive-supplied path is ever passed to an extraction API.
internal sealed class CheckedZip : IDisposable
{
    const int MaxEntries=2048;
    const long MaxArchive=256L<<20, MaxInflated=512L<<20;
    readonly ZipArchive zip;
    readonly Dictionary<string,ZipArchiveEntry> files=new(StringComparer.Ordinal);
    public IEnumerable<string> Keys=>files.Keys;
    public int EntryCount=>zip.Entries.Count;
    public long Length(string key)=>files.TryGetValue(key,out var entry)?entry.Length:throw new ReadFailure("invalid_zip");
    public async Task<byte[]> SmallAsync(string key,int limit,CancellationToken ct)
    {
        long n=Length(key);
        if(n<=0 || n>limit)throw new ReadFailure("invalid_zip");
        using var data=new MemoryStream((int)n);
        await ReadAsync(key,data,ct);
        return data.ToArray();
    }

    public CheckedZip(FileStream stream)
    {
        // Bound the central directory before ZipArchive allocates its collection. Single-volume classic ZIP only.
        if (stream.Length<22) throw new ReadFailure("invalid_zip");
        if (stream.Length>MaxArchive) throw new ReadFailure("over_budget");
        int length=(int)Math.Min(65557,stream.Length);
        Span<byte> suffix=new byte[length];
        stream.Position=stream.Length-length;
        stream.ReadExactly(suffix);
        int offset=suffix.LastIndexOf("PK\u0005\u0006"u8);
        if(offset<0 || length-offset<22) throw new ReadFailure("invalid_zip");
        var end=suffix[offset..];
        var count=BinaryPrimitives.ReadUInt16LittleEndian(end[10..]);
        var size=BinaryPrimitives.ReadUInt32LittleEndian(end[12..]);
        if (count is 0 or >MaxEntries || size>4<<20) throw new ReadFailure("over_budget");
        if (BinaryPrimitives.ReadUInt32LittleEndian(end[4..])!=0 || BinaryPrimitives.ReadUInt16LittleEndian(end[8..])!=count ||
            (long)BinaryPrimitives.ReadUInt32LittleEndian(end[16..])+size!=stream.Length-end.Length ||
            BinaryPrimitives.ReadUInt16LittleEndian(end[20..])+22!=end.Length)
            throw new ReadFailure("invalid_zip");
        stream.Position=0;
        zip=new ZipArchive(stream,ZipArchiveMode.Read,true,new UTF8Encoding(false,true));
        try
        {
            if(zip.Entries.Count!=count) throw new ReadFailure("invalid_zip");
            var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var directories=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            long expanded=0;
            foreach(var entry in zip.Entries)
            {
                bool folder=entry.FullName.EndsWith('/');
                string key=folder?entry.FullName[..^1]:entry.FullName;
                int type=(entry.ExternalAttributes>>16)&0xf000;
                if (!ArchiveFiles.Key(key) || key.Contains('\ufffd') ||
                    key.Split('/').Any(x=>x.StartsWith(".SceneTrove-",StringComparison.OrdinalIgnoreCase)) ||
                    !seen.Add(key.Normalize()) || entry.IsEncrypted ||
                    (entry.ExternalAttributes & ((int)FileAttributes.ReparsePoint|(int)FileAttributes.Device|
                        (int)FileAttributes.Offline))!=0 || type!=0 && type!=(folder?0x4000:0x8000) ||
                    !folder && (entry.ExternalAttributes & (int)FileAttributes.Directory)!=0 ||
                    folder && entry.Length!=0) throw new ReadFailure("unsafe_zip");
                for (int slash=key.IndexOf('/');slash>=0;slash=key.IndexOf('/',slash+1))
                    DirectoryKey(key[..slash],directories);
                if (folder) { DirectoryKey(key,directories); continue; }
                if (entry.CompressedLength is <0 or >MaxArchive || entry.Length is <0 or >MaxInflated ||
                    (expanded+=entry.Length)>MaxInflated || entry.Length>Math.Max(1,entry.CompressedLength)*250)
                    throw new ReadFailure("over_budget");
                files.Add(key,entry);
            }
            if (files.Keys.Any(k=>directories.ContainsKey(k.Normalize()))) throw new ReadFailure("unsafe_zip");
        }
        catch { zip.Dispose();throw; }
    }

    static void DirectoryKey(string name, Dictionary<string,string> parents)
    {
        string flat=name.Normalize();
        if (parents.TryGetValue(flat,out var prior) && prior!=name) throw new ReadFailure("unsafe_zip");
        parents[flat]=name;
    }

    public async Task<(long Size,string Hash)> ReadAsync(string key,Stream? output,CancellationToken ct)
    {
        if (!files.TryGetValue(key,out var entry) || entry.Length==0) throw new ReadFailure("invalid_zip");
        using var source=entry.Open();
        using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] buffer=new byte[(int)Math.Min(65536,entry.Length+1)];
        var crc=new System.IO.Hashing.Crc32();
        long total=0;
        int n;
        while ((n=await source.ReadAsync(buffer,ct))>0)
        {
            ct.ThrowIfCancellationRequested();
            if ((total+=n)>entry.Length) throw new ReadFailure("over_budget");
            hash.AppendData(buffer,0,n);
            crc.Append(buffer.AsSpan(0,n));
            if(output!=null) await output.WriteAsync(buffer.AsMemory(0,n),ct);
        }
        if (total!=entry.Length || crc.GetCurrentHashAsUInt32()!=entry.Crc32) throw new ReadFailure("invalid_zip");
        if(output is FileStream file)file.Flush(true);
        return (total,Convert.ToHexStringLower(hash.GetHashAndReset()));
    }

    public void Dispose()=>zip.Dispose();
}
