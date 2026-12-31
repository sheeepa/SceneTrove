using Microsoft.Win32.SafeHandles;
using SceneTrove.Adapters.Platform;
using SceneTrove.Kernel;
using SceneTrove.Modules.Relations.Contracts;

namespace SceneTrove.Adapters.Relations;

// The only destinations are three siblings under a library-owned area. No user path is accepted here.
public sealed class ManagedRepairs : IRepairWorkspace
{
    private readonly string workspace;
    private readonly string? expected;
    private string? areaIdentity;
    public string ManagedRoot { get; }

    public ManagedRepairs(string workspaceRoot)
    {
        workspace = FileIdentity.Plain(workspaceRoot);
        if (new DirectoryInfo(workspace).Parent == null) throw new ReadFailure("unsafe_path");
        ManagedRoot = Path.Combine(workspace, "RepairCopies");
        if (OperatingSystem.IsWindows())
        {
            using var pin = FileIdentity.DirectoryHandle(workspace);
            expected = FileIdentity.Inspect(pin, workspace, true).Value;
            if (Directory.Exists(ManagedRoot))
            {
                using var area = FileIdentity.DirectoryHandle(FileIdentity.Plain(ManagedRoot));
                areaIdentity = FileIdentity.Inspect(area, ManagedRoot, true).Value;
            }
        }
    }

    private string Place(string operation, string state)
    {
        if (!Guid.TryParseExact(operation, "N", out var guid) || guid == Guid.Empty ||
            state is not ("staged" or "published" or "held")) throw new ReadFailure("invalid_input");
        return Path.Combine(ManagedRoot, $"{operation}.{state}");
    }

    private string[] Occupied(RepairBatch batch) => new[] { "staged", "published", "held" }
        .Where(state => Path.Exists(Place(batch.Operation, state))).ToArray();

    private sealed class Area : IDisposable
    {
        private readonly SafeFileHandle parent;
        private readonly SafeFileHandle root;
        public Identity Current { get; }

        public Area(ManagedRepairs owner, bool create)
        {
            WindowsFileCommit.Require();
            parent = FileIdentity.DirectoryHandle(FileIdentity.Plain(owner.workspace));
            try
            {
                var expected = FileIdentity.Inspect(parent, owner.workspace, true);
                if (expected.Value != owner.expected) throw new ReadFailure("workspace_changed");
                if (create && !Directory.Exists(owner.ManagedRoot))
                {
                    if (owner.areaIdentity != null) throw new ReadFailure("workspace_changed");
                    WindowsFileCommit.CreateNew(owner.ManagedRoot);
                }
                root = FileIdentity.DirectoryHandle(FileIdentity.Plain(owner.ManagedRoot));
                try
                {
                    Current = FileIdentity.Inspect(root, owner.ManagedRoot, true);
                    if (Current.Volume != expected.Volume ||
                        Interlocked.CompareExchange(ref owner.areaIdentity, Current.Value, null) is { } prior &&
                        prior != Current.Value) throw new ReadFailure("workspace_changed");
                }
                catch { root.Dispose(); throw; }
            }
            catch { parent.Dispose(); throw; }
        }

        public void Dispose() { root.Dispose(); parent.Dispose(); }
    }

    public Task<RepairProof> StageAsync(RepairBatch batch, IReadOnlyDictionary<string, byte[]> inputs,
        Func<IReadOnlyDictionary<string, byte[]>, CancellationToken, Task> verify,
        Func<CancellationToken, Task> authorize, CancellationToken ct) =>
        Task.Run(async () =>
        {
            if (batch.Phase != "staging" || batch.Proof != null || inputs.Count != batch.Files.Length)
                throw new ReadFailure("invalid_input");
            await authorize(ct);
            using var area = new Area(this, true);
            var path = Place(batch.Operation, "staged");
            var tree = new RepairTree(path, batch.Files);
            if (Occupied(batch).Length != 0) throw new ReadFailure("repair_conflict");
            if (new DriveInfo(Path.GetPathRoot(path)!).AvailableFreeSpace < batch.Files.Sum(f => f.Bytes) + (8 << 20))
                throw new ReadFailure("insufficient_space");
            ct.ThrowIfCancellationRequested();
            WindowsFileCommit.CreateNew(path);
            using var folder = FileIdentity.DirectoryHandle(path);
            await tree.CreateAsync(area.Current, folder, inputs, authorize, ct);
            return await tree.CheckAsync(area.Current, folder, verify, ct);
        }, ct);

    public async Task<RepairLocation> LocateAsync(RepairBatch batch, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (batch.Proof == null) return new("interrupted", null, false);
        try
        {
            using var area = new Area(this, false);
            if (Occupied(batch) is not [var state]) return new("conflict", null, false);
            var path = Place(batch.Operation, state);
            using var folder = FileIdentity.DirectoryHandle(FileIdentity.Plain(path));
            var proof = await new RepairTree(path, batch.Files).CheckAsync(area.Current, folder, null, ct)
                .ConfigureAwait(false);
            return proof == batch.Proof ? new(state, path, true) : new("conflict", null, false);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ReadFailure)
        { return new("conflict", null, false); }
    }

    public async Task MoveAsync(RepairBatch batch, string from, string to, Func<CancellationToken, Task> authorize,
        CancellationToken ct)
    {
        if (batch.Proof == null || (batch.Phase, from, to) is not
            (("publishing", "staged", "published") or ("holding", "published", "held") or
             ("restoring", "held", "published"))) throw new ReadFailure("invalid_input");
        using var area = new Area(this, false);
        if (Occupied(batch) is not [var state] || state != from) throw new ReadFailure("repair_conflict");
        var path = Place(batch.Operation, from);
        using var held = WindowsFileCommit.Movable(FileIdentity.Plain(path));
        var proof = await new RepairTree(path, batch.Files).CheckAsync(area.Current, held, null, ct).ConfigureAwait(false);
        if (proof != batch.Proof || Occupied(batch) is not [var last] || last != state)
            throw new ReadFailure("repair_conflict");
        await authorize(ct).ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();
        var destination = Place(batch.Operation, to);
        WindowsFileCommit.Rename(held, destination);
        if (FileIdentity.Inspect(held, destination, true).Value != proof.Directory)
            throw new ReadFailure("repair_conflict");
    }
}
