namespace SceneTrove.Contracts;

// A plan describes a single approved request. It never contains a library path,
// search phrase, private bearer URL, account identifier or machine identifier.
public sealed record DownloadPlan(string Role,string Region,string[] Hosts,long Bytes,long Stored,
    long CacheBytes,long LibraryBytes,bool SameVolume,bool EnoughSpace,bool Cached);
public sealed record TransferProgress(string Phase,string Host,long Done,long Total,long Received);

public interface IPackDownloads
{
    DownloadPlan Plan(string role,string region);
    Task<PackFile> FetchAsync(DownloadPlan request,IProgress<TransferProgress> progress,CancellationToken token);
    Task<long> ClearAsync(string role,CancellationToken token);
}
