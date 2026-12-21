using Shijing.Contracts;
namespace Shijing.Client;

public sealed partial class CoreHost : IImports,IBatchObserver
{
    public Task<Confirmation> ArmAsync(ImportIntent intent,string operation,CancellationToken ct)=>Client.ArmAsync(intent,operation,ct);
    public Task<ImportRecord> SubmitAsync(ImportIntent intent,Confirmation ticket,CancellationToken ct)=>Client.SubmitAsync(intent,ticket,ct);
    public Task<ImportProgress> ImportProgressAsync(CancellationToken ct)=>Client.ImportProgressAsync(ct);
    public Task<LoadedBatch> ObserveAsync(string operation,EditorPair peer,CancellationToken ct)=>
        Client.ObserveAsync(operation,peer,ct);
    public Task<LocatedBatch> LocateAsync(LoadedBatch verified,EditorPair peer,CancellationToken ct)=>
        Client.LocateAsync(verified,peer,ct);
    public Task<ImportList> HistoryAsync(CancellationToken ct)=>Client.HistoryAsync(ct);
    public Task<ImportRecord> ImportStatusAsync(string operation,CancellationToken ct)=>Client.ImportStatusAsync(operation,ct);
    public Task<CancelImport> CancelImportAsync(string operation,CancellationToken ct)=>Client.CancelImportAsync(operation,ct);
}
public sealed partial class CoreClient : IImports,IBatchObserver
{
    public Task<Confirmation> ArmAsync(ImportIntent intent,string operation,CancellationToken ct)=>
        Send<Confirmation>("projects/arm",ct,_=>intent,operation);
    public Task<ImportRecord> SubmitAsync(ImportIntent intent,Confirmation ticket,CancellationToken ct)=>
        Send<ImportRecord>("projects/execute",ct,_=>new{intent,ticket=ticket.Ticket,confirmed=true},ticket.Operation);
    public Task<ImportProgress> ImportProgressAsync(CancellationToken ct)=>Send<ImportProgress>("projects/progress",ct);
    public Task<LoadedBatch> ObserveAsync(string operation,EditorPair peer,CancellationToken ct)=>
        Send<LoadedBatch>("projects/load",ct,_=>new{operation,handle=peer.Handle});
    public Task<LocatedBatch> LocateAsync(LoadedBatch verified,EditorPair peer,CancellationToken ct)=>
        Send<LocatedBatch>("projects/locate",ct,_=>new{operation=verified.Operation,proof=verified.Proof,handle=peer.Handle});
    public Task<ImportList> HistoryAsync(CancellationToken ct)=>Send<ImportList>("projects/history",ct);
    public Task<ImportRecord> ImportStatusAsync(string operation,CancellationToken ct)=>
        Send<ImportRecord>("projects/status",ct,_=>new{operation});
    public Task<CancelImport> CancelImportAsync(string operation,CancellationToken ct)=>
        Send<CancelImport>("projects/cancel",ct,_=>new{operation},operation);
}
