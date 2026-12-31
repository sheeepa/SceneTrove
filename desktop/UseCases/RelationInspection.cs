using System.Security.Cryptography;
using SceneTrove.Kernel;
using SceneTrove.Modules.Catalog.Contracts;
using SceneTrove.Modules.Relations.Contracts;

namespace SceneTrove.UseCases;

public sealed partial class RelationService
{
    private sealed class InMemoryFiles(IReadOnlyDictionary<string, byte[]> values, RepairFile[] files) : IFormatInputs
    {
        private readonly Dictionary<string, FormatFile> expected = files.ToDictionary(
            f => f.Key, f => new FormatFile(f.Key, f.Bytes, f.Sha256), StringComparer.Ordinal);

        public ValueTask<FormatFile?> FindAsync(string key, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            return ValueTask.FromResult(expected.GetValueOrDefault(key));
        }

        public ValueTask<int> ReadAsync(FormatFile file, long offset, Memory<byte> destination, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            if (offset < 0 || offset > file.Bytes || !expected.TryGetValue(file.Key, out var known) || known != file)
                throw new ReadFailure("unsafe_range");
            var bytes = values[file.Key];
            int length = (int)Math.Min(file.Bytes - offset, destination.Length);
            bytes.AsMemory((int)offset, length).CopyTo(destination);
            return ValueTask.FromResult(length);
        }
    }

    private async Task<Dictionary<string, byte[]>> InputsAsync(CatalogStamp stamp, RepairFile[] files, CancellationToken ct)
    {
        var bytes = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var file in files)
        {
            ct.ThrowIfCancellationRequested();
            byte[] value = await source.ReadBytesAsync(stamp, file.Source, checked((int)file.Bytes), ct).ConfigureAwait(false);
            if (value.LongLength != file.Bytes || Convert.ToHexStringLower(SHA256.HashData(value)) != file.Sha256)
                throw new ReadFailure("source_changed");
            bytes.Add(file.Key, value);
        }
        return bytes;
    }

    private async Task VerifyAsync(RepairLayout plan, IReadOnlyDictionary<string, byte[]> bytes, CancellationToken ct)
    {
        var entry = plan.Files[0];
        var inputs = new InMemoryFiles(bytes, plan.Files);
        var primary = new FormatFile(entry.Key, entry.Bytes, entry.Sha256);
        var output = await inspector.InspectAsync(new(primary, Preview: false), inputs, ct).ConfigureAwait(false);
        if (output.Status is not ("ready" or "implicitScene") || output.Unreal != null ||
            output.References.Length != plan.References.Length) throw new ReadFailure("unresolved_reference");
        var observed = new List<ReferenceCheck>();
        foreach (var reference in output.References)
        {
            var expected = await inputs.FindAsync(reference.Key, ct);
            if (!reference.Available || expected == null || expected.Bytes != reference.Bytes ||
                !string.Equals(expected.Sha256, reference.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new ReadFailure("unresolved_reference");
            observed.Add(new(reference.OwnerKey ?? entry.Key, reference.Role, reference.Key));
        }
        static IEnumerable<ReferenceCheck> Sorted(IEnumerable<ReferenceCheck> items) => items
            .OrderBy(f => f.OwnerKey, StringComparer.Ordinal).ThenBy(f => f.Role, StringComparer.Ordinal)
            .ThenBy(f => f.Key, StringComparer.Ordinal);
        if (!Sorted(observed).SequenceEqual(Sorted(plan.References)))
            throw new ReadFailure("reference_mismatch");
    }
}
