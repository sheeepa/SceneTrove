using System.Globalization;
using SceneTrove.Adapters.Platform;
using SceneTrove.Adapters.Storage;
using SceneTrove.Contracts;
using SceneTrove.Kernel;

namespace SceneTrove.StudioHost;

internal sealed partial class LibraryBackup
{
    readonly CancellationTokenSource stopping=new();
    volatile string? warning;
    string DailyFolder => Path.Combine(Default,"Daily");
    Task? monitor;
    long observed;
    volatile int attempted;

    public BackupState Status()
    {
        var last=records.Active().FirstOrDefault();
        return new(records.Keep,last==null?null:DateOnly.FromDayNumber(last.Day).ToString("yyyy-MM-dd",CultureInfo.InvariantCulture),warning);
    }

    public async Task SetRetentionAsync(int keep,string operation,CancellationToken ct)
    {
        await serial.WaitAsync(ct);
        try { records.Set(keep,operation); attempted=0; }
        finally { serial.Release(); }
    }

    internal void Start()
    {
        monitor=Task.Run(async()=>
        {
            using var timer=new PeriodicTimer(TimeSpan.FromSeconds(5));
            try
            {
                while (await timer.WaitForNextTickAsync(stopping.Token)) await FlushAsync();
            }
            catch(OperationCanceledException) when(stopping.IsCancellationRequested) { }
            finally { await FlushAsync(); }
        });
    }

    async Task FlushAsync()
    {
        long change=database.CommittedChanges;
        if (change==observed) return;
        int day=DateOnly.FromDateTime(DateTime.Now).DayNumber;
        if (attempted==day) { observed=change; return; }
        // A broken or busy destination must not accumulate partial snapshots every time an edit commits.
        attempted=day;
        try
        {
            await DailyAsync(day,default);
            if (records.Keep==0) attempted=0;
        }
        catch(Exception error) when (error is not OutOfMemoryException)
        {
            // A failed backup must not roll the committed edit back or silently replace an earlier copy.
            warning="backup_failed";
        }
        observed=change;
    }

    internal async Task DailyAsync(int day,CancellationToken ct)
    {
        await serial.WaitAsync(ct);
        try
        {
            int keep=records.Keep;
            if (keep==0) { warning=null; return; }
            if (keep is <1 or >90) throw new ReadFailure("invalid_record");
            var prior=records.Active();
            if (prior.Length==512) throw new ReadFailure("over_budget");
            if (prior.Any(x=>x.Day>=day)) return;
            var proof=Publish(Guid.NewGuid().ToString("N"),DailyFolder,day,ct);
            var entry=Bind(Path.Combine(DailyFolder,proof.Operation),proof);
            records.Published(entry);
            warning=null;
            int verified=1;
            foreach(var old in prior)
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    string folder=Path.Combine(DailyFolder,old.Operation);
                    var check=Verify(folder,ct);
                    if (check.Operation!=old.Operation || check.Owner!=proof.Owner || check.Day!=old.Day ||
                        Bind(folder,check)!=old) throw Invalid();
                    if (verified++<keep) continue;
                    var files=new Dictionary<string,string> { [Receipt]=old.Receipt,[Catalog]=old.Database };
                    if(old.Migration!=null) files.Add(Migration,old.Migration);
                    DailyRetirement.Retire(DailyFolder,old.Operation,old.FolderId,files);
                    records.Retire(old);
                }
                catch(Exception e) when(e is IOException or UnauthorizedAccessException or ReadFailure)
                { warning="retained_unverified"; }
            }
        }
        finally { serial.Release(); }
    }

    static DailySnapshot Bind(string folder,Proof proof)
    {
        using var dir=new ArchiveFiles.Folder(folder);
        string Key(string name,string? expected)
        {
            using var file=dir.Open(name);
            var id=FileIdentity.Inspect(file.SafeFileHandle,file.Name,false);
            string hash=Hash(file);
            if(expected!=hash) throw Invalid();
            return id.Value+":"+hash;
        }
        return new(proof.Operation,proof.Day??throw Invalid(),dir.Identity.Value,
            Key(Receipt,Digest(System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(proof,Json))),
            Key(Catalog,proof.Sha256),proof.Attachment==null?null:Key(Migration,proof.Attachment));
    }

    public async ValueTask DisposeAsync()
    {
        stopping.Cancel();
        if(monitor!=null) await monitor;
        await serial.WaitAsync();
        serial.Release();
        stopping.Dispose();
    }
}
