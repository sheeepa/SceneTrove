namespace SceneTrove.Contracts;

public sealed record SearchState(
    string Phase, bool Running, string Operation, int Config, int? Active, string? IndexRev, int? Previous, string? Fault,
    int Assets, int Previews, int Total, int Done, int Inferred, int Reused, long Encoded, long Hits,int Captioned,int Generated,int Failures,int CheckedFiles,int Eligible,SearchCheckpoint? Saved,bool Acceleration=false,long Repeated=0,bool PriorChanged=false,bool CanCaption=true,
    string? CaptionSource=null,int Examined=0,string Purpose="",int Covered=0,int CoveredImages=0,bool Partial=false);
public sealed record SearchCheckpoint(int Config,string? Source,long Vectors,long Captions);
public sealed record CaptionReply(string AssetId,string[]? Fields);
public interface IIndexControl
{
    Task<SearchState> PauseIndexAsync(string expectedOperation,string operation,CancellationToken ct);
}
public interface ISmart
{
    Task<CaptionReply> ReadCaptionAsync(string id,CancellationToken ct);
    Task<SearchState> ReadSearchAsync(CancellationToken token);
    Task<SearchState> ChangeSearchAsync(string command,int? config,string? source,string operation,CancellationToken token);
}

public sealed record PictureReference(string Token,string Mode,string ScopeEpoch,string CatalogRev,string IndexRev,
    int ExpiresInMs,bool Reused,int Encoded);
public sealed record ReleaseReference(bool Released);
public interface IReferences
{
    Task<PictureReference> PrepareImageAsync(Asset? source,byte[]? external,string mode,string modifier,CancellationToken ct);
    Task<ReleaseReference> ReleaseImageAsync(string token,CancellationToken ct);
}
