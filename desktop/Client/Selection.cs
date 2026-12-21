using Shijing.Contracts;

namespace Shijing.Client;

public sealed partial class CoreHost : ISelection
{
    public Task<Desk> ReadAsync(CancellationToken ct) => Client.ReadAsync(ct);
    public Task<Outcome> ChangeAsync(Edit edit,string operation,CancellationToken ct) => Client.ChangeAsync(edit,operation,ct);
    public Task<Outcome> LookupAsync(string operation,CancellationToken ct) => Client.LookupAsync(operation,ct);
}
public sealed partial class CoreClient : ISelection
{
    public Task<Desk> ReadAsync(CancellationToken ct) => Send<Desk>("desk",ct);
    public Task<Outcome> LookupAsync(string operation,CancellationToken ct) =>
        Send<Outcome>("operations/"+Uri.EscapeDataString(operation),ct);
    public Task<Outcome> ChangeAsync(Edit edit,string operation,CancellationToken ct) => edit switch
    {
        Edit.Members e=>Send<Outcome>("selection/members",ct,_=>new
            {e.ExpectedRev,e.ScopeEpoch,e.CatalogRev,e.Shelf,e.Insert,members=e.MembersList},operation,HttpMethod.Put),
        Edit.Annotations e=>Send<Outcome>("selection/annotations",ct,_=>new
            {e.ExpectedRev,e.ScopeEpoch,e.CatalogRev,e.Items},operation,HttpMethod.Put),
        Edit.Basket e => Send<Outcome>("basket",ct,_=> new {e.ExpectedRev,e.Items},operation,HttpMethod.Put),
        Edit.Favorite e => Send<Outcome>("favorites/"+Uri.EscapeDataString(e.AssetId),ct,
            _=>new {e.ExpectedRev,e.Selected},operation,HttpMethod.Put),
        Edit.Correction e => Send<Outcome>("corrections/"+Uri.EscapeDataString(e.AssetId),ct,
            _=>new {e.ExpectedRev,e.Note,e.Form},operation,HttpMethod.Put),
        Edit.FileDecision e => Send<Outcome>("projects/file",ct,_=>new {e.SceneId,e.EntryId,e.AssetId,e.Revision},operation),
        Edit.Save e => Send<Outcome>("scenes",ct,_=>new {e.ExpectedRev,e.SceneId,e.Title,e.Note,e.Entries},operation),
        _ => throw new ArgumentException(nameof(edit))
    };
}
