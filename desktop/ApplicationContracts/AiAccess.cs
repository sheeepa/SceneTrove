namespace SceneTrove.ApplicationContracts;

// The desktop owns approval. This interface has no remote counterpart.
public sealed record AccessPack(string Id, string Name, string Source);
public sealed record AccessPeer(string PairCode, bool Granted, string[] PackIds, bool Previews, DateTimeOffset ExpiresAt,
    bool Organize=false, bool CheckExport=false, string? Client=null,bool Backup=false,bool Relationships=false,bool Basket=false,bool SaveCollection=false,bool Move=false,bool Products=false,bool Sheets=false,bool Projects=false,bool DeepReview=false,bool ModelJobs=false,bool PictureQuery=false,bool Comparison=false,string? OriginalAccess=null,bool WorkspaceRequests=false,StudioGrant Studio=StudioGrant.None,bool Automatic=false);

public sealed record ClientIdentity(string Id,string Label);
public sealed record ClientApproval(bool Previews, bool Organize, bool CheckExport, string? Client=null,
    string? ResumeClientId=null,bool Backup=false,bool Relationships=false,bool Basket=false,bool SaveCollection=false,
    string? MoveTicket=null,bool Products=false,string? SheetTicket=null,string? ProjectTicket=null,bool DeepReview=false,bool ModelJobs=false,byte[]? ReferenceImage=null,ApprovedComparison? Comparison=null,WorkspaceReview? Review=null,StudioAccess? Studio=null,bool Automatic=false);

// Only the trusted UI can create this approval. A client cannot set its own identity or permissions.
public interface IClientApproval : IAiAccess
{
    Task<ClientIdentity[]> ReceiptOwnersAsync(CancellationToken ct);
    Task GrantOperationsAsync(string pairCode,string snapshot,string[] packIds,ClientApproval approval,CancellationToken ct);
}
public sealed record AccessStatus(bool Enabled, string Library, string Config, string Snapshot,
    AccessPack[] Packs, AccessPeer[] Peers);

// The owner can see pending requests without exposing arguments, responses or peer identities.
public interface IClientWork
{
    int ActiveRequests {get;}
    bool TryDisableIfIdle();
}

public interface IAiAccess
{
    Task<AccessStatus> StatusAsync(CancellationToken ct);
    void Enable();
    void Disable();
    Task GrantAsync(string pairCode, string snapshot, string[] packIds, bool previews, CancellationToken ct);
    void Revoke(string pairCode);
}
