using System.Text.Json;
using SceneTrove.Kernel;

namespace SceneTrove.ApplicationContracts;

// Explicit projections only. No paths, domain entities, service errors or database keys.
public static class StudioOutput
{
    public static ReadFailure Denied()=>new("not_available");
    public static ReadFailure Invalid()=>new("invalid_input");
    public static ReadReply Data<T>(T body)=>new(Data:JsonSerializer.SerializeToElement(body,StudioAction.Json));
    public static ReadReply Done()=>Data(new {applied=true});
    public static string Text(string? value)=>!string.IsNullOrWhiteSpace(value) && value.Length<=512 &&
        !value.Any(char.IsControl)?value:throw Invalid();
    public static string? Safe(string? s)=>s is {Length:<=2048} && !s.Any(char.IsControl) &&
        !s.Contains('\\') && !s.Contains(":/") && !s.StartsWith('/')?s:null;
    public static ReadReply Page<T>(IEnumerable<T> rows,StudioOptions options)
    {
        var offset=options.Offset??0;
        var list=rows.Skip(offset).Take(25).ToArray();
        return Data(new {items=list.Take(24),next_offset=list.Length>24?offset+24:(int?)null});
    }
}
