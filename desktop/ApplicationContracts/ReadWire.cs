using System.Buffers.Binary;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SceneTrove.ApplicationContracts;

public sealed record MemberToken(string AssetId,string Revision);
public sealed record ReadCall(string Tool, string? Query = null, string? Mode = null,
    string[]? PackIds = null, string? Kind = null, int? MaxHeightMm = null, string? Without = null,
    string? Cursor = null, int? Limit = null, string? AssetId = null, string? Revision = null,
    string? Action = null, string? RequestId = null, string? Tag = null, string? PlanId = null, string? UndoOf = null,string? DisplayName=null,
    string? PeerId=null,string? PeerRevision=null,string? Relation=null,string? Change=null,
    int? MaxWidthMm=null,string? MainColor=null,string? FileFormat=null,
    MemberToken[]? Members=null,CommonFields? Product=null,int? Part=null,JsonElement? Options=null,string? ProjectId=null);
public sealed record ReadReply(string? Error = null, JsonElement? Data = null, byte[]? Png = null, byte[]? Original = null);
public sealed record ReadFrame(long Id, ReadCall? Call = null, ReadReply? Reply = null,
    bool Cancel = false, int Version = 1);

public static class ReadWire
{
    public static string PipeName => "SceneTrove.Read.1." + Convert.ToHexString(
        System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(Environment.UserName)))[..24];

    static readonly JsonSerializerOptions Json = new()
    {
        MaxDepth = 16,
        RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public static async Task WriteAsync(Stream stream, ReadFrame frame, CancellationToken ct)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(frame, Json);
        if (bytes.Length > (frame.Reply == null ? 16384 : 786432)) throw new InvalidDataException();
        byte[] size = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(size, bytes.Length);
        await stream.WriteAsync(size, ct).ConfigureAwait(false);
        await stream.WriteAsync(bytes, ct).ConfigureAwait(false);
    }

    public static async Task<ReadFrame?> ReadAsync(Stream stream, CancellationToken ct, bool fromClient = false)
    {
        byte[] size = new byte[4];
        if (await stream.ReadAsync(size.AsMemory(0, 1), ct).ConfigureAwait(false) == 0) return null;
        await stream.ReadExactlyAsync(size.AsMemory(1), ct).ConfigureAwait(false);
        var length = BinaryPrimitives.ReadInt32LittleEndian(size);
        if (length < 2 || length > (fromClient ? 16384 : 786432)) throw new InvalidDataException();
        byte[] bytes = new byte[length];
        await stream.ReadExactlyAsync(bytes, ct).ConfigureAwait(false);
        return JsonSerializer.Deserialize<ReadFrame>(bytes, Json) is { Version: 1 } message
            ? message : throw new InvalidDataException();
    }
}
