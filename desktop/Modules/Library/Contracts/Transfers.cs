using SceneTrove.Kernel;

namespace SceneTrove.Modules.Library.Contracts;

// Stored in the existing per-library operations journal. No executable payload, paths to inputs or reusable grant.
public sealed record CopyEntry(string Key, long Bytes, string Sha256, string? Identity = null,
    AssetReference? Original = null, string? Approval = null);
public sealed record CopyBatch(string Operation, string Library, string Parent, string ParentIdentity, string Leaf,
    string? SourceId, string Step, string? FolderIdentity, CopyEntry[] Entries, string Origin, long Created);

public interface ICopyJournal
{
    CopyBatch? Find(string operation);
    CopyBatch[] Recent();
    void Begin(CopyBatch batch, CatalogStamp expected);
    void Advance(CopyBatch previous, CopyBatch next, CatalogStamp expected, LinkedRoot? root = null);
}
