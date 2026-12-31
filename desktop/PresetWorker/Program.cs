using System.Buffers.Binary;
using System.Text.Json;
using SceneTrove.Modules.Validation.Contracts;
using SceneTrove.Modules.Validation.Application;

using var input=Console.OpenStandardInput();
using var output=Console.OpenStandardOutput();

T Receive<T>()
{
    Span<byte> header=stackalloc byte[4];
    input.ReadExactly(header);
    int size=BinaryPrimitives.ReadInt32LittleEndian(header);
    if(size is < 1 or > 16384) throw new InvalidDataException();
    byte[] bytes=new byte[size];
    input.ReadExactly(bytes);
    return JsonSerializer.Deserialize<T>(bytes)??throw new InvalidDataException();
}

void Send<T>(T data)
{
    var bytes=JsonSerializer.SerializeToUtf8Bytes(data);
    Span<byte> header=stackalloc byte[4];
    BinaryPrimitives.WriteInt32LittleEndian(header,bytes.Length);
    output.Write(header);
    output.Write(bytes);
    output.Flush();
}

try
{
    var challenge=Receive<PresetChallenge>();
    if(challenge.Token.Length!=64) return 2;
    Send(challenge);
    var values=Receive<PresetValues>();
    if (values.Context!=challenge || values.Rules.Length is 0 or >7 || values.Values.Count!=values.Rules.Length) return 2;
    var policy=new NumericPolicy();
    var states=values.Rules.Select(r=>policy.Evaluate(r.Field,r.Min,r.Max,r.Required,values.Values[r.Field])).ToArray();
    Send(new PresetResult(challenge,states));
    return 0;
}
catch(Exception) { return 1; }
