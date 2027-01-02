using System.Collections.Frozen;
using System.Text.Json;
using System.Text.Json.Serialization;
using SceneTrove.Kernel;

namespace SceneTrove.ApplicationContracts;

[Flags]
public enum StudioGrant { None=0, Read=1, Edit=2, Render=4, Manage=8, Navigate=16 }

// The schema and the trusted dispatcher share this allowlist. Arguments never select a handler or library.
public sealed record StudioAction(string Key,StudioGrant Grant,int Min=0,int Max=0,string Options="",
    bool Write=false,bool Inputs=false,bool Session=false)
{
    const StudioGrant R=StudioGrant.Read,E=StudioGrant.Edit,V=StudioGrant.Render,M=StudioGrant.Manage,N=StudioGrant.Navigate;
    public string Tool=>Grant switch {R=>"studio_query",E=>"studio_edit",V=>"studio_view",M=>"studio_manage",N=>"studio_ue",
        _=>throw new InvalidOperationException()};
    public BuiltinId Owner {get;internal init;}
    public static IReadOnlyList<StudioAction> All=>BuiltinModules.Operations;
    public static StudioAction Require(string tool,string? key)=>
        key!=null && BuiltinModules.Actions.TryGetValue(key,out var action) && action.Tool==tool
            ?action:throw new ReadFailure("invalid_input");
    internal void Validate()
    {
        if(!Enum.IsDefined(Grant) || Grant==StudioGrant.None || Write && Grant is R or V ||
            Min<0 || Max<Min || Max>24 || Inputs && Min==0 || string.IsNullOrWhiteSpace(Key))
            throw new InvalidOperationException("Invalid studio operation "+Key);
        var options=Options.Split(' ',StringSplitOptions.RemoveEmptyEntries);
        if(options.Distinct().Count()!=options.Length || options.Any(name=>!StudioFields.Types.ContainsKey(name)))
            throw new InvalidOperationException("Unknown operation option "+Key);
    }
    public static readonly JsonSerializerOptions Json=new()
    {
        PropertyNamingPolicy=JsonNamingPolicy.SnakeCaseLower,
        UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,AllowDuplicateProperties=false,
        RespectNullableAnnotations=true,RespectRequiredConstructorParameters=true,MaxDepth=10,
        Converters={new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower,false)}
    };
    public StudioOptions Parse(JsonElement? options)
    {
        if(options==null)return new();
        if(options is not {ValueKind:JsonValueKind.Object} input ||
            input.EnumerateObject().Any(p=>p.Value.ValueKind==JsonValueKind.Null || !Options.Split(' ').Contains(p.Name)))
            throw new ReadFailure("invalid_input");
        try {return input.Deserialize<StudioOptions>(Json)??throw new ReadFailure("invalid_input");}
        catch(JsonException){throw new ReadFailure("invalid_input");}
    }
}

public static class StudioFields
{
    public static readonly System.Collections.Frozen.FrozenDictionary<string,string> Types=
        new Dictionary<string,string>
        {
            ["id"]="string",["name"]="string",["text"]="string",["form"]="string",
            ["offset"]="integer",["value"]="integer",["enabled"]="boolean",["captions"]="boolean",
            ["u"]="number",["v"]="number",["patch"]="object",["filter"]="object",["camera"]="object",
            ["texture"]="object",["choices"]="array",["notes"]="array",["rules"]="array"
        }.ToFrozenDictionary(StringComparer.Ordinal);
}

public sealed record StudioOptions(string? Id=null,string? Name=null,string? Text=null,string? Form=null,
    int? Offset=null,int? Value=null,bool? Enabled=null,bool? Captions=null,MetadataPatch? Patch=null,
    AssetCondition? Filter=null,CameraPose? Camera=null,TextureSettings? Texture=null,double? U=null,double? V=null,
    bool[]? Choices=null,string[]? Notes=null,NumericRule[]? Rules=null);

public sealed record StudioRequest(StudioAction Action,StudioOptions Options,AssetReference[] Items,
    CatalogStamp Stamp,PackKey[] Packs,Func<CancellationToken,Task> Check,
    Func<AssetReference,CancellationToken,Task<MemberToken>> Expose,string Operation);
public sealed record StudioAccess(StudioGrant Grants,Func<StudioRequest,CancellationToken,Task<ReadReply>> Run,
    Func<string,PackKey[],CancellationToken,Task<EditorScope>>? Project=null,Action<string>? CheckProject=null);

// Trusted callbacks are assembled in-process. No delegates or service references cross the wire.
public sealed record StudioServices(string LibraryId,IOrganization? Organization,IAssetRights? Rights,
    IMetadataExchange? Sheets,IModelCenter? Models,IBackgroundJobs? Jobs,IModelViewer? Viewer,ITextureAccess? Textures,
    IRelationshipAccess? Relations,IProjectDelivery? Projects,IFileTransfer? Transfer,
    Func<PackKey[],CancellationToken,Task<bool>> FullScope,Func<RenderedView,byte[]> Encode,
    Func<CancellationToken,Task> CoverChanged,Func<StudioRequest,CancellationToken,Task<ReadReply>> Session,
    Func<EditorFocus,CancellationToken,Task>? Focus=null);

public static class StudioPolicy
{
    const StudioGrant Known=StudioGrant.Read|StudioGrant.Edit|StudioGrant.Render|StudioGrant.Manage|StudioGrant.Navigate;
    public static void Validate(StudioGrant grants,bool previews,bool full)
    {
        if((grants & ~Known)!=0 || grants.HasFlag(StudioGrant.Render) && !previews ||
            grants.HasFlag(StudioGrant.Edit) && !grants.HasFlag(StudioGrant.Read) ||
            grants.HasFlag(StudioGrant.Manage) && !full)throw new ReadFailure("not_available");
    }

    public static void Require(StudioGrant grants,StudioAction action)
    {
        if(!ReferenceEquals(StudioAction.Require(action.Tool,action.Key),action) ||
            !grants.HasFlag(action.Grant) || action.Grant==StudioGrant.Edit && !grants.HasFlag(StudioGrant.Read))
            throw new ReadFailure("not_available");
    }
}
