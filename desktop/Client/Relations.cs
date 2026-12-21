using Shijing.Contracts;
namespace Shijing.Client;

public sealed partial class CoreHost : IRelationships
{
    public Task<RelationshipView> RelationsAsync(string id,CancellationToken ct)=>Client.RelationsAsync(id,ct);
    public Task<Similarities> DuplicatesAsync(string id,CancellationToken ct)=>Client.DuplicatesAsync(id,ct);
    public Task<Registered> DecideAsync(RelationshipView view,PeerKey peer,string action,string operation,CancellationToken ct)=>
        Client.DecideAsync(view,peer,action,operation,ct);
}
public sealed partial class CoreClient : IRelationships
{
    public Task<RelationshipView> RelationsAsync(string id,CancellationToken ct)=>
        Send<RelationshipView>("library/relations/"+Uri.EscapeDataString(id),ct);
    public Task<Similarities> DuplicatesAsync(string id,CancellationToken ct)=>
        Send<Similarities>("library/duplicates/"+Uri.EscapeDataString(id),ct);
    public Task<Registered> DecideAsync(RelationshipView view,PeerKey peer,string action,string operation,CancellationToken ct)=>
        Send<Registered>("library/relations/"+Uri.EscapeDataString(view.Root.AssetId),ct,_=>new{action,revision=view.Root.Rev,
            peer=peer.AssetId,peerRevision=peer.Revision,expected=view.Stamp},operation);
}
