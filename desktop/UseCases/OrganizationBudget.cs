using System.Buffers;
using System.Text.Json;
using SceneTrove.Kernel;

namespace SceneTrove.UseCases;

// Count encoded bytes without allocating a complete rejected document. The storage
// adapter must enforce the same limit before parsing untrusted persisted bytes.
internal static class OrganizationBudget
{
    internal const int MaxBatch = 128;
    internal const int MaxDocument = 4 * 1024 * 1024;
    internal const int MaxPlans = 16 * 1024 * 1024;

    sealed class Meter : IBufferWriter<byte>
    {
        byte[] block = new byte[4096];
        internal int Bytes { get; private set; }

        public void Advance(int count)
        {
            if (count < 0 || count > block.Length || count > MaxDocument - Bytes)
                throw new ReadFailure("limit_exceeded");
            Bytes += count;
        }

        byte[] Get(int sizeHint)
        {
            if (sizeHint is < 0 or > MaxDocument) throw new ReadFailure("limit_exceeded");
            if (sizeHint > block.Length) block = new byte[sizeHint];
            return block;
        }

        public Memory<byte> GetMemory(int sizeHint = 0) => Get(sizeHint);
        public Span<byte> GetSpan(int sizeHint = 0) => Get(sizeHint);
    }

    internal static int Bytes<T>(T document)
    {
        var meter = new Meter();
        using var writer = new Utf8JsonWriter(meter);
        JsonSerializer.Serialize(writer, document);
        writer.Flush();
        return meter.Bytes;
    }

    internal static void AddRow<T>(ref int total, T row)
    {
        total += Bytes(row);
        if (total > MaxDocument) throw new ReadFailure("limit_exceeded");
    }
}
