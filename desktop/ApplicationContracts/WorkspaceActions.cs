using SceneTrove.Kernel;

namespace SceneTrove.ApplicationContracts;

public enum WorkspaceTarget { Library, Source, Pack, Pair, Asset }
public sealed record WorkspaceAction(string Key,WorkspaceTarget Target,string Chinese,string English,bool Routine=false,bool Named=false)
{
    public BuiltinId Owner {get;internal init;}
    public static IReadOnlyList<WorkspaceAction> All=>BuiltinModules.Requests;
    public static WorkspaceAction Find(string? key)=>key!=null && BuiltinModules.OwnerActions.TryGetValue(key,out var action)
        ?action:throw new ReadFailure("invalid_input");
}

// Only the desktop receives resolved references. Replies contain a state, never local identifiers.
public sealed record WorkspaceProposal(WorkspaceAction Action,CatalogStamp Stamp,PackKey? Pack,
    PackKey? Destination,AssetReference? Asset,string? Title,string Client);
public enum WorkspaceDecision { Declined, Completed, Interrupted }
public delegate Task<WorkspaceDecision> WorkspaceReview(WorkspaceProposal proposal,Func<Task> recheck,CancellationToken ct);
