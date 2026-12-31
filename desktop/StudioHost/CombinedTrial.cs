using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;
using SceneTrove.Modules.Delivery.Application;
using SceneTrove.Modules.Delivery.Contracts;

namespace SceneTrove.StudioHost;

internal sealed partial class ProjectDelivery
{
    internal sealed record JointSelection(ProjectDelivery Source,string ApprovedReview);
    internal sealed record JointPreview(string Operation,string Project,string Digest,int Selected,int Blocked);

    // The caller supplies live, separately approved reviews from the same application account.
    // No static current library, saved connection or cross-library writer is used.
    internal sealed class JointTrial
    {
        readonly (ProjectDelivery Source,Review Review)[] contributions;
        readonly Dictionary<string,(ProjectDelivery Source,Review Review)> byLibrary;
        readonly TrialItem[] items;
        public JointPreview Preview {get;}

        internal JointTrial(JointSelection[] selections)
        {
            if(selections.Length is <2 or >8)throw new ReadFailure("invalid_input");
            contributions=selections.Select(s=>(s.Source,s.Source.Pending(s.ApprovedReview))).ToArray();
            var first=contributions[0];
            string project=first.Review.Target.Project;
            var rows=new List<TrialItem>();
            byLibrary=[];
            foreach(var (source,review) in contributions)
            {
                if(source.Account!=first.Source.Account || review.Client!=null || review.Target.Project!=project ||
                   !review.Target.Compatible || !review.Target.Simulated ||
                   review.Target.Generation!=first.Review.Target.Generation ||
                   !byLibrary.TryAdd(review.Inputs.Stamp.LibraryId,(source,review)))throw Unavailable();
                int offset=rows.Count;
                foreach(var item in TrialActions.Prepare(review.Result))
                    rows.Add(item with {Id=offset+item.Id,Needs=item.Needs?.Select(n=>n+offset).ToArray()});
            }
            if(rows.Count>2048)throw new ReadFailure("limit_exceeded");
            var active=rows.Where(r=>r.State=="planned").ToArray();
            if(active.Length==0 || active.Select(r=>r.Mapping.Normalize()).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=active.Length)
                throw new ReadFailure("mapping_conflict");
            items=rows.ToArray();
            Preview=new(Token(),project,Digest(contributions.Select(p=>new {p.Review.Id,p.Review.Digest})),
                rows.Count,rows.Count-active.Length);
        }

        internal async Task<TrialReport[]> ConfirmAsync(string operation,string digest,CancellationToken ct)
        {
            if(operation!=Preview.Operation || digest!=Preview.Digest)throw new ReadFailure("operation_mismatch");
            var primary=contributions[0];
            var acquired=new List<ProjectDelivery>();
            try
            {
                foreach(var (source,_) in contributions.OrderBy(p=>p.Review.Inputs.Stamp.LibraryId,StringComparer.Ordinal))
                {
                    if(!await source.prepare.WaitAsync(0,ct))throw new ReadFailure("busy");
                    acquired.Add(source);
                }
                using var target=TrialStorage.Take(Preview.Project);
                var ledger=primary.Source.Ledger;
                TrialReport[] Reports(TrialOperation result)=>contributions.Select(p=>p.Source.Report(result,ct)).ToArray();
                foreach(var (source,review) in contributions)
                {
                    if(source.Pending(review.Id)!=review)throw Stale();
                    source.CheckCurrent(review,ct);
                }
                if(ledger.Lookup(operation) is {} existing)
                {
                    if(existing.Intent!=digest || existing.Project!=Preview.Project)throw new ReadFailure("operation_mismatch");
                    return Reports(existing);
                }
                if(ledger.Read(Preview.Project).Pending!=null)throw new ReadFailure("reconcile_required");
                foreach(var (source,review) in contributions)await source.RecheckAsync(review,ct);
                var start=ledger.Begin(new(operation,Preview.Project,"desktop",digest,Digest(items),"send",null,
                    "running",items,DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()),primary.Review.Target.Generation);
                var result=await primary.Source.DispatchAsync(start,async item=>
                {
                    var (source,review)=byLibrary[item.Source.LibraryId];
                    if(source.Pending(review.Id)!=review)throw Stale();
                    await source.VerifyCurrentAsync(review,item,ct);
                },ct);
                return Reports(result);
            }
            finally {foreach(var source in acquired)source.prepare.Release();}
        }
    }

    string Account=>owner.ApplicationHome??throw Unavailable();
    void CheckCurrent(Review review,CancellationToken ct)=>scope.Verify(review.Inputs.Stamp,ct);
    Task VerifyCurrentAsync(Review review,TrialItem item,CancellationToken ct)=>
        inputs.VerifyOriginalAsync(item,review.Inputs.Stamp,ct);
}
