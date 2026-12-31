using SceneTrove.Kernel;

namespace SceneTrove.Modules.Delivery.Contracts;

// Only the isolated target simulator consumes these records. A trial receipt is not a verified use.
public sealed record TrialItem(int Id,AssetReference Source,string Mapping,string Fingerprint,string Permission,
    string Purpose,string Digest,string Action,string State,string[] Issues,string? CreatedBy=null,int[]? Needs=null);
public sealed record TrialOperation(string Id,string Project,string Actor,string Intent,string Plan,string Kind,
    string? Prior,string State,TrialItem[] Items,long Started);
public sealed record TrialState(ProjectTarget Target,ProjectObject[] Objects,string? Pending);

public interface ITrialLedger
{
    void Register(ProjectTarget target);
    ProjectTarget[] Known();
    TrialState Read(string id);
    TrialOperation? Lookup(string op);
    TrialOperation[] History(string project,string library);
    TrialOperation Begin(TrialOperation operation,long generation);
    TrialOperation Sending(string op,int item);
    void Receive(string op,int item,Func<TrialOperation,TrialItem,TrialState,(ProjectObject[] Objects,string State)> decide);
    TrialOperation Confirm(string op,int item,Func<TrialOperation,TrialItem,TrialState,string,bool> agrees);
    TrialOperation Finish(string op,Func<TrialItem[],string> summary);
}
