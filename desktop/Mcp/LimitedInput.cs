using System.Text.Json;

namespace SceneTrove.Mcp;

// Check message boundaries before the SDK allocates strings. Ambiguous JSON-RPC envelopes
// end the connection; a repeated "params" must not replace an explicit empty pack scope.
internal sealed class LimitedInput(Stream source) : Stream
{
    private readonly byte[] buffer = new byte[64 * 1024 + 1];
    private int start, end, available;

    public override bool CanRead => true;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
    public override void Flush() { }
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] bytes, int offset, int count) => throw new NotSupportedException();

    public override int Read(byte[] bytes, int offset, int count) =>
        ReadAsync(bytes.AsMemory(offset, count)).AsTask().GetAwaiter().GetResult();

    public override async ValueTask<int> ReadAsync(Memory<byte> destination, CancellationToken ct = default)
    {
        if (destination.IsEmpty) return 0;
        int scanned = 0;
        while (available == 0)
        {
            var offset = buffer.AsSpan(start + scanned, end - start - scanned).IndexOfAny((byte)'\n', (byte)'\r');
            if (offset >= 0)
            {
                var length = scanned + offset;
                CheckEnvelope(buffer.AsMemory(start, length));
                available = length + 1;
                break;
            }
            scanned = end - start;
            if (scanned == buffer.Length) throw new InvalidDataException();
            if (start != 0)
            {
                buffer.AsSpan(start, scanned).CopyTo(buffer);
                start = 0;
                end = scanned;
            }
            var count = await source.ReadAsync(buffer.AsMemory(end), ct);
            if (count == 0) return 0; // A client disconnect cannot submit a partial command.
            end += count;
        }

        int result = Math.Min(available, destination.Length);
        buffer.AsMemory(start, result).CopyTo(destination);
        start += result;
        available -= result;
        return result;
    }

    private static void CheckEnvelope(ReadOnlyMemory<byte> frame)
    {
        if (frame.IsEmpty) return;
        if (frame.Span.Contains((byte)0) || frame.Span[0] >= 128) throw new InvalidDataException();
        try
        {
            using var doc = JsonDocument.Parse(frame);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return;
            HashSet<string> fields = new(StringComparer.Ordinal);
            foreach (var p in doc.RootElement.EnumerateObject())
                if (!fields.Add(p.Name)) throw new InvalidDataException();
        }
        catch (JsonException) { } // The SDK reports ordinary parse errors.
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) source.Dispose();
        base.Dispose(disposing);
    }
}
