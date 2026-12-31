using SceneTrove.Kernel;
namespace SceneTrove.Modules.Library.Contracts;

// Scope and catalog revisions are part of the persisted job, instance IDs and permissions are not.
public sealed record IndexPreference(bool Automatic,string Profile,bool Captions);
public sealed record QueuedIndex(string State,string? Operation,string? Scope,string? Catalog,int Attempts,
    string? Problem,long Sequence,IndexPreference Settings);

public interface IJobJournal
{
    QueuedIndex Inspect();
    QueuedIndex Tick(bool rebuild = false);
    QueuedIndex Configure(IndexPreference preference);
    QueuedIndex Start(string operation,CatalogStamp stamp);
    void Finish(string operation,string state,string? problem);
    void Hold(string next);
    void Abandon(string sourceId,long revision);
}
