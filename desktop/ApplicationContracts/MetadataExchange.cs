using SceneTrove.Kernel;

namespace SceneTrove.ApplicationContracts;

public sealed record ColumnBinding(string Column,string? Field);
public sealed record SheetInspection(string Ticket,string Format,int Rows,ColumnBinding[] Columns,string Digest);
public sealed record SheetPreview(string Ticket,string Format,bool Import,string File,int Count,string Digest,
    MetadataDifference[] Differences,string[] Names);
public sealed record SheetResult(string Ticket,bool Import,int Count,string Digest);
public sealed record ApprovedSheet(string Ticket,bool Import,Func<CancellationToken,Task<SheetResult>> Execute);

public sealed record VocabularyItem(string Path,bool Category,string? Color,string[] Aliases,string[] Previous,int Count);
public sealed record VocabularySnapshot(long Version,VocabularyItem[] Terms,bool CanUndo);
public sealed record VocabularyEdit(string Action,string Path="",bool Category=false,string? Target=null,
    string[]? Aliases=null,string? Color=null,string? File=null);
public sealed record VocabularyDelta(VocabularyItem? Before,VocabularyItem? After);
public sealed record VocabularyPreview(string Ticket,string Action,string? File,string Digest,int Affected,
    VocabularyDelta[] Changes);

// Explicit public fields only. No paths, IDs, errors from native providers or client details.
public sealed record AppBuildInfo(string Version,string Distribution,string Architecture,string Runtime,
    int LibraryFormat,bool PublicUpdate);
public sealed record DiagnosticsPreview(string Ticket,string File,string Text,string Digest);

public sealed record QualityReport(AssetReference Asset,string Name,string Format,NumericReading[] Results,
    long Bytes,int? TextureCount,string? Engine,string[] Findings);
public sealed record QualityBatch(string Id,string Generation,QualityReport[] Items);
public interface IMetadataExchange
{
    AppBuildInfo Build {get;}
    Task<QualityBatch> ReviewQualityAsync(string id,string generation,AssetReference[] selected,CancellationToken ct);
    Task<SheetPreview> ExportQualityAsync(string folder,string id,string generation,AssetReference[] selected,
        CancellationToken ct,string? client=null);
    Task<DiagnosticsPreview> PreviewDiagnosticsAsync(string parent,CancellationToken ct,string? client=null);
    Task<VocabularySnapshot> VocabularyAsync(CancellationToken ct);
    Task<VocabularyPreview> PreviewVocabularyAsync(long version,VocabularyEdit edit,CancellationToken ct,string? client=null);
    Task<SheetInspection> InspectAsync(string file,CancellationToken ct);
    Task<SheetPreview> PreviewImportAsync(string ticket,ColumnBinding[] mapping,AssetReference[] selected,
        CancellationToken ct,string? client=null);
    Task<SheetPreview> PreviewExportAsync(string format,string parent,AssetReference[] selected,
        CancellationToken ct,string? client=null);
    Task<SheetResult> ApplyAsync(string ticket,CancellationToken ct);
}
