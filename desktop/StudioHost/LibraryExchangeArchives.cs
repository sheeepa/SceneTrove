using System.Text;
using SceneTrove.Adapters.Platform;
using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;
using static SceneTrove.StudioHost.ArchivePreflight;
using static SceneTrove.StudioHost.LibraryExchange;

namespace SceneTrove.StudioHost;

internal sealed class LibraryExchangeArchives(ManagedSession session)
{
    readonly SemaphoreSlim gate = new(1, 1);
    readonly LocalSources disk = new();
    ArchiveOperation? pending;
    Action? verifyReceiver;
    (ArchiveOperation Plan, string Identity, ArchiveReceipt Receipt)? completed;

    void OutsideLibrary(string folder)
    {
        if (disk.Overlaps(session.Home, folder) || session.AllRoots().Any(r => disk.Overlaps(r.Path, folder)))
            throw new ReadFailure("overlap");
        FileTransfer.Protect(Path.GetDirectoryName(folder)??throw new ReadFailure("invalid_path"));
    }

    ArchivePlan Prepare(string parent, ArchiveContents data, string? from, CatalogStamp? stamp,
        Dictionary<string, ArchiveSource> sources, HashSet<string> issues)
    {
        using var folder = new ArchiveFiles.Folder(parent);
        string ticket = Token();
        string output = Path.Combine(folder.Name, (from == null ? "Archive-" : "Restored-") + data.Id);
        OutsideLibrary(output);
        if (from != null && disk.Overlaps(from, output)) throw new ReadFailure("overlap");
        if (Path.Exists(output) || new DirectoryInfo(output).LinkTarget != null) issues.Add("conflict");
        long bytes = data.Files.Sum(f => f.Bytes);
        try { ArchiveFiles.Space(parent, bytes); }
        catch (ReadFailure e) { issues.Add(e.Code); }
        var list = data.Files.Select(f => new ArchiveMember(f.Asset, f.Name, f.Bytes, f.Selected, f.Rights.Length > 0)).ToArray();
        if (issues.Count == 0)
        {
            Validate(data);
            pending = new(ticket, folder.Name, output, folder.Identity.Value, data, Hash(Encode(data)), Expires,
                from, stamp, sources, from == null ? null : disk.RootIdentity(from));
        }
        return new(issues.Count == 0 ? ticket : null, output, list, bytes, issues.Order().ToArray(), from != null);
    }

    public Task<ArchivePlan> PreviewArchiveAsync(AssetReference[] assets, string parent, CancellationToken ct,
        SessionBinding? receiver=null,Action? check=null,NativeSet? native=null)
    {
        if (assets is not { Length: >= 1 and <= 128 } || assets.Distinct().Count() != assets.Length ||
            assets.Any(a => a.LibraryId != session.LibraryId)) throw new ReadFailure("invalid_input");
        var selected = assets.ToArray();
        return Task.Run(async () =>
        {
            await gate.WaitAsync(ct);
            try
            {
                pending = null;
                if((receiver==null)!=(check==null))throw new ReadFailure("invalid_input");
                verifyReceiver=check;
                verifyReceiver?.Invoke();
                var view = session.Catalog.Snapshot();
                var sources = new Dictionary<string, ArchiveSource>();
                var issues = new HashSet<string>();
                var (document,verified) = await CollectAsync(session, view, selected, sources, issues, ct,native!=null);
                view=verified;
                if (session.Catalog.Snapshot().Stamp != view.Stamp) throw new ReadFailure("stale_snapshot");
                if(receiver!=null)document=document with {Format=2,Binding=receiver,Native=native};
                verifyReceiver?.Invoke();
                return Prepare(parent, document, null, view.Stamp, sources, issues);
            }
            finally { gate.Release(); }
        }, ct);
    }

    public Task<ArchivePlan> PreviewRestoreAsync(string archive, string parent, CancellationToken ct) => Task.Run(async () =>
    {
        await gate.WaitAsync(ct);
        try
        {
            pending = null;
            verifyReceiver=null;
            using var source = new ArchiveFiles.Folder(archive);
            var data = Read(source, ct);
            if(data.Binding!=null)throw new ReadFailure("invalid_archive");
            await VerifyAsync(source, data, true, ct);
            await LibraryExchangeInspection.VerifyAsync(session.ArchiveInspector, source, data, ct);
            return Prepare(parent, data, source.Name, null, [], []);
        }
        finally { gate.Release(); }
    }, ct);

    void Current(ArchiveOperation task, ArchiveFile member)
    {
        if (task.RestoreFrom != null) return;
        var source = task.Sources[member.Name];
        if (session.Catalog.Snapshot().Stamp != task.Stamp || !disk.Current(source.Root) ||
            !disk.Unchanged(source.Root, source.File) || Permission(session, member.Asset) != member.Rights)
            throw new ReadFailure("stale_snapshot");
    }

    static async Task VerifyAsync(ArchiveFiles.Folder output, ArchiveContents data, bool archive, CancellationToken ct)
    {
        if (archive)
        {
            if (Hash(Encode(Read(output, ct))) != Hash(Encode(data))) throw new ReadFailure("archive_changed");
        }
        else output.CheckTree(data.Files.Select(m => m.Name), ct);
        foreach (var member in data.Files)
        {
            await using var file = output.Open(archive ? "Files/" + member.Name : member.Name);
            await ArchiveFiles.CopyAsync(file, null, member.Bytes, member.Sha256, ct);
        }
    }

    public Task<ArchiveReceipt> PublishAsync(string ticket, CancellationToken ct) => Task.Run(async () =>
    {
        await gate.WaitAsync(ct);
        try
        {
            if (completed is { } prior && prior.Plan.Ticket == ticket)
            {
                using var existing = new ArchiveFiles.Folder(prior.Receipt.Directory);
                if (existing.Identity.Value != prior.Identity) throw new ReadFailure("archive_changed");
                await VerifyAsync(existing, prior.Plan.Document, !prior.Receipt.Restored, ct);
                return prior.Receipt;
            }
            if (pending is not { } task || task.Ticket != ticket || task.Expires <= Environment.TickCount64)
                throw new ReadFailure("stale_snapshot");
            verifyReceiver?.Invoke();
            using var parent = new ArchiveFiles.Folder(task.Parent);
            if (parent.Identity.Value != task.ParentIdentity || Path.Exists(task.Target)) throw new ReadFailure("conflict");
            OutsideLibrary(task.Target);
            long bytes = task.Document.Files.Sum(f => f.Bytes);
            ArchiveFiles.Space(parent.Name, bytes);
            bool restore = task.RestoreFrom != null;
            using var archive = restore ? new ArchiveFiles.Folder(task.RestoreFrom!) : null;
            if (archive != null && (archive.Identity.Value != task.RestoreIdentity ||
                Hash(Encode(Read(archive, ct))) != task.Digest)) throw new ReadFailure("archive_changed");
            foreach (var file in task.Document.Files) Current(task, file);
            string staging = Path.Combine(parent.Name, ".SceneTrove-" + task.Ticket + ".pending");
            OutsideLibrary(staging);
            ct.ThrowIfCancellationRequested();
            pending = null;
            using var execution=new OutputOperation(session.ApplicationHome,task.Ticket,session.LibraryId,
                parent.Identity.Value,Path.GetFileName(task.Target),task.Digest,task.Document.Files.Length,true);
            if(Path.Exists(task.Target) || parent.Identity.Value!=task.ParentIdentity) throw new ReadFailure("conflict");
            FileIdentity.Create(staging);
            string identity;
            using (var output = new ArchiveFiles.Folder(staging))
            {
                identity = output.Identity.Value;
                long remaining = bytes;
                foreach (var member in task.Document.Files)
                {
                    ct.ThrowIfCancellationRequested();
                    Current(task, member);
                    verifyReceiver?.Invoke();
                    ArchiveFiles.Space(parent.Name, remaining);
                    var source = restore ? null : task.Sources[member.Name];
                    using var folder = source == null ? null : new ArchiveFiles.Folder(source.Root.Path);
                    if (folder != null && folder.Identity.Value != source!.Root.Identity)
                        throw new ReadFailure("source_changed");
                    await using var input = archive != null ? archive.Open("Files/" + member.Name) :
                        folder!.Open(source!.File.Key);
                    await using var file = output.Create(restore ? member.Name : "Files/" + member.Name);
                    await ArchiveFiles.CopyAsync(input, file, member.Bytes, member.Sha256, ct);
                    remaining -= member.Bytes;
                }
                if (!restore)
                {
                    using var manifest = output.Create(Manifest);
                    manifest.Write(Encode(task.Document));
                    manifest.Flush(true);
                    using var hashes = output.Create(Seal);
                    hashes.Write(Encoding.ASCII.GetBytes(task.Digest + "  " + Manifest + "\n"));
                    hashes.Flush(true);
                }
                await VerifyAsync(output, task.Document, !restore, ct);
                foreach (var member in task.Document.Files) Current(task, member);
                if (archive != null && Hash(Encode(Read(archive, ct))) != task.Digest)
                    throw new ReadFailure("archive_changed");
            }
            ct.ThrowIfCancellationRequested();
            OutsideLibrary(task.Target);
            verifyReceiver?.Invoke();
            ArchiveFiles.Publish(staging, identity, task.Target);
            var result = new ArchiveReceipt(task.Target, task.Document.Files.Length, bytes, task.Digest, restore);
            using(var published=new ArchiveFiles.Folder(task.Target))
            {
                if(published.Identity.Value!=identity) throw new ReadFailure("archive_changed");
                await VerifyAsync(published,task.Document,!restore,ct);
                execution.Verified(identity);
                completed = (task, identity, result);
                execution.Recorded(identity);
            }
            return result;
        }
        finally { gate.Release(); }
    }, ct);
}
