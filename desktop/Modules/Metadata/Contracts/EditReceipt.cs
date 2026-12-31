using SceneTrove.Kernel;

namespace SceneTrove.Modules.Metadata.Contracts;

// A label is for display only. The desktop assigns the principal, restricted to one library.
public sealed record EditOwner(string Id,string Label);
public sealed record EditReceipt(EditOwner Principal, string Scope, string Action, string Request,
    string Digest, AssetReference Target, string Operation, long Version, bool Undo);
public sealed record ApprovedEdit(EditReceipt Receipt,Action<CatalogStamp> Check);

public interface IEditReceipts
{
    EditOwner[] Owners(CatalogStamp expected);
    EditReceipt? FindEdit(CatalogStamp expected,string principal,string scope,string action,string request);
    void SaveLink(CatalogStamp stamp,long version,string document,AssetReference peer,ApprovedEdit edit,CancellationToken ct);
    void SaveApproved(CatalogStamp expected,MetadataBook next,ApprovedEdit edit,CancellationToken ct);
}
