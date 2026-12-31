using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using SceneTrove.Adapters.Platform;
using SceneTrove.Adapters.Storage;
using SceneTrove.Kernel;
using SceneTrove.Modules.Delivery.Contracts;

namespace SceneTrove.StudioHost;

internal sealed class TrialStorage : IDisposable
{
    readonly ArchiveFiles.Folder folder;
    readonly FileStream lease;
    public ITrialLedger Ledger {get;}
    public TrialStorage(string account,string library)
    {
        var parent=FileIdentity.Plain(Path.Combine(account,"SceneTrove","Studio"),true);
        if(new LocalSources().Overlaps(parent,library))throw new ReadFailure("overlap");
        Directory.CreateDirectory(parent);
        folder=new ArchiveFiles.Folder(parent);
        try
        {
            using var exclusive=Take("initialize-"+folder.Identity.Value);
            var file=Path.Combine(parent,"Delivery.sqlite");
            foreach(string suffix in new[]{"","-journal","-shm","-wal"})
            {
                var info=new FileInfo(file+suffix);
                if(info.LinkTarget!=null || info.Exists && suffix is "-shm" or "-wal")throw new ReadFailure("unsafe_path");
                if(!info.Exists)continue;
                using var held=File.OpenHandle(info.FullName,FileMode.Open,FileAccess.Read,FileShare.ReadWrite);
                FileIdentity.Inspect(held,info.FullName,false);
                LegacyEvidence.SingleStream(held);
            }
            bool fresh=!File.Exists(file);
            lease=File.Open(file,fresh?FileMode.CreateNew:FileMode.Open,FileAccess.ReadWrite,FileShare.ReadWrite);
            FileIdentity.Inspect(lease.SafeFileHandle,file,false);
            LegacyEvidence.SingleStream(lease.SafeFileHandle);
            if(!fresh)
            {
                Span<byte> header=stackalloc byte[72];
                if(lease.Length<header.Length)throw new ReadFailure("invalid_record");
                lease.ReadExactly(header);
                if(!header[..16].SequenceEqual("SQLite format 3\0"u8) ||
                   BinaryPrimitives.ReadInt32BigEndian(header[68..])!=TrialLedger.Identity)
                    throw new ReadFailure("invalid_record");
            }
            Ledger=new TrialLedger(file,fresh);
        }
        catch {lease?.Dispose();folder.Dispose();throw;}
    }

    public static IDisposable Take(string identity)
    {
        // Creation grants exclusive presence until the handle closes, across app windows and processes.
        var id=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identity)));
        var lease=new Mutex(false,@"Global\SceneTrove.Trial."+id,out var acquired);
        if(acquired)return lease;
        lease.Dispose();
        throw new ReadFailure("target_busy");
    }

    public void Dispose()
    {
        try {((IDisposable)Ledger).Dispose();}
        finally {lease.Dispose();folder.Dispose();}
    }
}
