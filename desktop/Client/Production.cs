using Shijing.Contracts;
namespace Shijing.Client;

public sealed partial class CoreHost : IProduction
{
    public Task<WorkflowSettings> PoliciesAsync(CancellationToken ct)=>Client.PoliciesAsync(ct);
    public Task<Registered> SavePolicyAsync(WorkflowTemplate t,CancellationToken ct)=>Client.SavePolicyAsync(t,ct);
    public Task<WorkshopAudit> AuditAsync(WorkshopScope s,CancellationToken ct)=>Client.AuditAsync(s,ct);
    public Task<CopyPreview> PreviewCopiesAsync(CopyRequest r,CancellationToken ct)=>Client.PreviewCopiesAsync(r,ct);
    public Task<CopyPreview> ResumeCopiesAsync(string id,CancellationToken ct)=>Client.ResumeCopiesAsync(id,ct);
    public Task<CopyResponse> AcceptCopiesAsync(string ticket,string id,CancellationToken ct)=>Client.AcceptCopiesAsync(ticket,id,ct);
    public Task<CopyResponse> MoveCopiesAsync(CopyRun r,string action,CancellationToken ct)=>Client.MoveCopiesAsync(r,action,ct);
    public Task<WorkshopHistory> CopiesAsync(CancellationToken ct)=>Client.CopiesAsync(ct);
    public Task<CopyReceipt> ReceiptAsync(string id,CancellationToken ct)=>Client.ReceiptAsync(id,ct);
    public string SaveMaterialPlan(string preview)=>SaveLibraryReport("MaterialReports",preview);
}
public sealed partial class CoreClient
{
    static string CopyOp()=>Guid.NewGuid().ToString("N");
    public Task<WorkflowSettings> PoliciesAsync(CancellationToken ct)=>Send<WorkflowSettings>("production",ct);
    public Task<Registered> SavePolicyAsync(WorkflowTemplate t,CancellationToken ct)=>
        Send<Registered>("production/templates",ct,_=>t,CopyOp());
    public Task<WorkshopAudit> AuditAsync(WorkshopScope s,CancellationToken ct)=>
        Send<WorkshopAudit>("production/audit",ct,_=>s);
    public Task<CopyPreview> PreviewCopiesAsync(CopyRequest r,CancellationToken ct)=>
        Send<CopyPreview>("production/preview",ct,_=>r);
    public Task<CopyPreview> ResumeCopiesAsync(string id,CancellationToken ct)=>
        Send<CopyPreview>("production/resume/"+Uri.EscapeDataString(id),ct,_=>new{});
    public Task<CopyResponse> AcceptCopiesAsync(string ticket,string id,CancellationToken ct)=>
        Send<CopyResponse>("production/accept",ct,_=>new{ticket,confirm=true,consent=true},id);
    public Task<CopyResponse> MoveCopiesAsync(CopyRun r,string action,CancellationToken ct)=>
        Send<CopyResponse>("production/runs/"+Uri.EscapeDataString(r.Id),ct,_=>new{r.Step,action},CopyOp());
    public Task<WorkshopHistory> CopiesAsync(CancellationToken ct)=>Send<WorkshopHistory>("production/runs",ct);
    public Task<CopyReceipt> ReceiptAsync(string id,CancellationToken ct)=>
        Send<CopyReceipt>("production/runs/"+Uri.EscapeDataString(id),ct);
}
