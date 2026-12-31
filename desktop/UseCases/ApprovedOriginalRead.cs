using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;

namespace SceneTrove.UseCases;

public sealed partial class AuthorizedReads
{
    async Task<ReadReply> ReadOriginalAsync(ReadCall call,CatalogStamp stamp,CancellationToken ct)
    {
        if(project?.Original is not {} grant || call!=new ReadCall("read_approved_file",
            PlanId:project.Ticket,Action:grant.Action,Part:call.Part) || grant.Action is not ("path" or "bytes"))
            throw new ReadFailure("not_available");
        if(call.Part!=null && grant.Action=="path")throw new ReadFailure("invalid_input");
        await snapshot.FinishAsync(stamp,ct);
        var result=await grant.Read(call.Part,ct);
        await snapshot.FinishAsync(stamp,ct);
        if(result.Bytes is <1 or >(30L<<30) || result.Sha256.Length!=64 || !result.Sha256.All(char.IsAsciiHexDigit))
            throw new ReadFailure("not_available");
        if(grant.Action=="path")
        {
            if(result.Body!=null || string.IsNullOrWhiteSpace(result.Location) || result.Part!=null || result.NextPart!=null)
                throw new ReadFailure("operation_mismatch");
            return Data(new {plan_id=project.Ticket,path=result.Location,bytes=result.Bytes,sha256=result.Sha256});
        }
        int number=call.Part??1;
        long offset=(number-1L)*OriginalResponse.BlockSize;
        if(result.Location!=null || result.Body is not {Length:>0 and <=OriginalResponse.BlockSize} bytes ||
            result.Part!=number || offset<0 || bytes.Length!=Math.Min(OriginalResponse.BlockSize,result.Bytes-offset) ||
            result.NextPart!=(offset+bytes.Length<result.Bytes?(int?)(number+1):null))
            throw new ReadFailure("operation_mismatch");
        return Data(new {plan_id=project.Ticket,bytes=result.Bytes,sha256=result.Sha256,
            part=number,next_part=result.NextPart,offset}) with {Original=bytes};
    }
}
