using System.Security.Cryptography;
using SceneTrove.Contracts;

namespace SceneTrove.Client;

// Pinned compressed sizes and archive hashes. PackSpec separately authenticates
// the full (uncompressed) member manifest. These checks use the same open file.
internal sealed record ArchivePin(string Role,long Bytes,string Sha256)
{
    public static readonly ArchivePin[] Known=[
        new("Search",1837296913,"237345f311ed949d6c015db3036884c5deb8167a3aa1bd5d02bcee57ccab2c9a"),
        new("Caption",1946919829,"44a36588eed07f0f0a32fdb181def0c7c02575a658124bb3d0c490313ea2adcd"),
        new("Accelerator",4410023167,"6c0f636e02c37eb2a9c83dc50eb92ec7bc64a98c0d99c9906173df9c5b5bd9c7")];

    public static ArchivePin Get(string role)=>Known.SingleOrDefault(x=>x.Role==role)??throw new InvalidDataException();
    public string Cached(string cache)=>Path.Combine(cache,Sha256,PackSpec.Get(Role).Archive);

    public void Verify(FileStream file,IProgress<ComponentProgress> progress,CancellationToken token)
    {
        if(file.Length!=Bytes)throw new InvalidDataException();
        using var digest=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var block=new byte[1024*1024];
        int n;
        long last=0;
        while((n=file.Read(block))>0)
        {
            token.ThrowIfCancellationRequested();
            digest.AppendData(block,0,n);
            if(file.Position-last>=16*1024*1024 || file.Position==Bytes)
            {
                progress.Report(new("archive",file.Position,Bytes));
                last=file.Position;
            }
        }
        if(file.Position!=Bytes || !Convert.ToHexString(digest.GetHashAndReset()).Equals(Sha256,StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException();
        file.Position=0;
    }
}

