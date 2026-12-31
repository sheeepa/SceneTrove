using System.Buffers.Binary;
using System.Text.Json;
using System.Text.Json.Serialization;
using SceneTrove.Kernel;
using SceneTrove.ApplicationContracts;
using SceneTrove.Modules.Catalog.Contracts;

namespace SceneTrove.Adapters.Formats;

internal sealed record WorkerFacts(string Status, string Format, string Kind, string Version, string Unit,
    string Basis, int?[] XyzMm, double[]? Raw, uint? Triangles, uint? Instances, uint? Slots, uint? Lods,
    int? Width, int? Height, int? Depth, bool? Alpha, string Space, FormatLabel[] Parts,
    UnrealMetadata? Unreal, string PreviewReason);

internal sealed record WorkerMessage(int V, string Token, int Seq, string Op, string? Key = null,
    string? Owner = null, string? Role = null, long? Offset = null, int? Count = null,
    WorkerFacts? Facts = null, string? Code = null,PixelLayout? Pixels=null,MeshEvidence? Mesh=null);

internal sealed class FormatPipe(Stream input, Stream output)
{
    internal const int Version=2;
    static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase, MaxDepth = 16,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false, RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true
    };

    internal string Token { get; } = Guid.NewGuid().ToString("N");
    int sequence;

    public async Task SendAsync<T>(T header, byte[] bytes, CancellationToken ct)
    {
        var metadata = JsonSerializer.SerializeToUtf8Bytes(header, Json);
        if (metadata.Length > 32768 || bytes.Length > FormatInputs.FileLimit) throw new ReadFailure("budget");
        var lengths = new byte[8];
        BinaryPrimitives.WriteInt32LittleEndian(lengths, metadata.Length);
        BinaryPrimitives.WriteInt32LittleEndian(lengths.AsSpan(4), bytes.Length);
        await output.WriteAsync(lengths, ct).ConfigureAwait(false);
        await output.WriteAsync(metadata, ct).ConfigureAwait(false);
        if (bytes.Length > 0) await output.WriteAsync(bytes, ct).ConfigureAwait(false);
        await output.FlushAsync(ct).ConfigureAwait(false);
    }

    public Task ReplyAsync(string status, byte[] bytes, CancellationToken ct) =>
        SendAsync(new { v = Version, token = Token, seq = sequence, op = status }, bytes, ct);

    public async Task<(WorkerMessage Message, byte[] Body)> ReceiveAsync(bool catalog, CancellationToken ct, bool viewport = false,bool pixels=false)
    {
        var lengths = new byte[8];
        await input.ReadExactlyAsync(lengths, ct).ConfigureAwait(false);
        int size = BinaryPrimitives.ReadInt32LittleEndian(lengths);
        int count = BinaryPrimitives.ReadInt32LittleEndian(lengths.AsSpan(4));
        if (size is < 1 or > (4 << 20) || count < 0 ||
            count > (viewport || pixels || catalog ? FormatInputs.FileLimit : FormatInputs.PreviewLimit) ||
            ++sequence > 256) throw new ReadFailure("invalid_format_response");
        byte[] metadata = new byte[size];
        await input.ReadExactlyAsync(metadata, ct).ConfigureAwait(false);
        WorkerMessage? response;
        try { response = JsonSerializer.Deserialize<WorkerMessage>(metadata, Json); }
        catch (JsonException) { throw new ReadFailure("invalid_format_response"); }
        if (response is not { V: Version } || response.Token != Token || response.Seq != sequence ||
            count > 0 && response.Op != (pixels ? "pixels" : viewport ? "viewport" : "catalog"))
            throw new ReadFailure("invalid_format_response");
        var body = new byte[count];
        if (count > 0) await input.ReadExactlyAsync(body, ct).ConfigureAwait(false);
        return (response, body);
    }

    public async Task ExpectEndAsync(CancellationToken ct)
    {
        if (await input.ReadAsync(new byte[1], ct).ConfigureAwait(false) != 0)
            throw new ReadFailure("invalid_format_response");
    }
}
