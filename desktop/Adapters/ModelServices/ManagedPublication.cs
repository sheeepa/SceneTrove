using SceneTrove.Kernel;
using SceneTrove.Modules.Search.Contracts;

namespace SceneTrove.Adapters.Models;

public sealed partial class SqliteVectorStore
{
    readonly Dictionary<SealedIndex,bool> checkedIndexes=[];
    long dataVersion=-1;

    VectorGeneration? Bound(SealedIndex? item)
    {
        if(item==null)return null;
        var grant=item.Generation;
        if(publication!=null && publication.CurrentScope!=grant.Scope)return null;
        using var cmd=Command("SELECT seal FROM generations WHERE id=$id",("$id",grant.Id));
        var value=cmd.ExecuteScalar();
        if(value==null)return null;
        if(value is not string seal || seal!=item.Seal || grant.Scope.LibraryId!=libraryId ||
            ReadGeneration(grant.Id)!=grant)return null;
        // A closed secondary is allowed to read only its authorized subset. Each such row
        // is verified by ReadRows. The owning library verifies the whole seal once on open.
        if(external)return grant;
        using var version=Command("PRAGMA data_version");
        long revision=Convert.ToInt64(version.ExecuteScalar());
        if(dataVersion!=revision){checkedIndexes.Clear();dataVersion=revision;}
        if(!checkedIndexes.TryGetValue(item,out var verified))
        {
            try { verified=Seal(grant,CancellationToken.None)==seal; }
            catch(ReadFailure e) when(e.Code is "invalid_index" or "incomplete_index"){verified=false;}
            if(checkedIndexes.Count>=4)checkedIndexes.Clear();
            checkedIndexes.Add(item,verified);
        }
        return verified?grant:null;
    }

    VectorState ManagedState(IndexPointer pointer,string? pending) =>
        new(pointer.Epoch,Bound(pointer.Active),Bound(pointer.Previous),external?null:ReadGeneration(pending));

    void PublishManaged(string id,string epoch,CancellationToken ct)
    {
        lock(gate)
        {
            ct.ThrowIfCancellationRequested();
            var before=publication!.Read();
            if(before.Epoch!=epoch || Inspect().Pending is not {} draft || draft.Id!=id)
                throw new ReadFailure("stale_snapshot");
            // Validate the full generation outside the catalog transaction. A failure before
            // the switch leaves either a resumable draft or an unreferenced sealed result.
            var next=new SealedIndex(draft,Seal(draft,ct));
            Commit(()=>
            {
                using var seal=Command("""
                    UPDATE generations SET seal=$hash WHERE id=$id AND seal IS NULL AND
                    EXISTS (SELECT 1 FROM heads WHERE singleton=1 AND pending=$id)
                    """,("$hash",next.Seal),("$id",id));
                if(seal.ExecuteNonQuery()!=1)throw new ReadFailure("stale_snapshot");
                using var clear=Command("UPDATE heads SET pending=NULL WHERE singleton=1 AND pending=$id",("$id",id));
                if(clear.ExecuteNonQuery()!=1)throw new ReadFailure("stale_snapshot");
                ct.ThrowIfCancellationRequested();
            });
            if(publication.CurrentScope!=draft.Scope)throw new ReadFailure("stale_snapshot");
            if(Bound(next)!=draft)throw new ReadFailure("invalid_index");
            publication.Switch(before,next,ct);
        }
    }

    void RollbackManaged(string previous,string epoch,CancellationToken ct)
    {
        lock(gate)
        {
            ct.ThrowIfCancellationRequested();
            var before=publication!.Read();
            if(before.Epoch!=epoch || before.Previous is not {} old || old.Generation.Id!=previous ||
                Inspect().Previous!=old.Generation)throw new ReadFailure("stale_snapshot");
            if(Seal(old.Generation,ct)!=old.Seal)throw new ReadFailure("invalid_index");
            publication.Switch(before,old,ct);
        }
    }

    // Called on the next build, under the same exclusive writer lock as staging.
    // Row enumerations hold gate until disposed. External readers hold the closed-library lease.
    void RetireUnbound(string buildingSpace)
    {
        if(publication==null)return;
        var current=publication.Read();
        using var prune=Command("""
            DELETE FROM generations WHERE seal IS NOT NULL AND space=$building
              AND id IS NOT $current AND id IS NOT $previous
              AND id IS NOT (SELECT pending FROM heads WHERE singleton=1)
              AND id IS NOT (SELECT active FROM heads WHERE singleton=1)
              AND id IS NOT (SELECT previous FROM heads WHERE singleton=1);
            DELETE FROM payloads WHERE key NOT IN (SELECT doc FROM members UNION SELECT picture FROM members
                WHERE picture IS NOT NULL UNION SELECT label FROM members WHERE label IS NOT NULL
                    UNION SELECT json_extract(a.value,'$.Key') FROM members m, json_each(m.evidence,'$.Angles') a);
            """,("$building",buildingSpace),("$current",current.Active?.Generation.Id),("$previous",current.Previous?.Generation.Id));
        prune.ExecuteNonQuery();
    }
}
