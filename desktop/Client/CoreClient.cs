using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Shijing.Contracts;

namespace Shijing.Client;

public sealed partial class CoreClient : IBrowse, IDirectories, IPositions, IDisposable
{
    internal Action<string,double,double,double,double>? Timed {get;init;}
    readonly HttpClient http;
    readonly string instance;
    readonly string profile;
    static readonly JsonSerializerOptions json = new(JsonSerializerDefaults.Web)
    {
        RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true
    };

    public CoreClient(int port, string profile, string instance, string key)
    {
        this.profile = profile;
        this.instance = instance;
        http = new(new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false, UseCookies = false })
        {
            BaseAddress = new($"http://127.0.0.1:{port}/v1/"),
            Timeout = TimeSpan.FromMinutes(6),
            MaxResponseContentBufferSize = 8 * 1024 * 1024
        };
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", key);
        http.DefaultRequestHeaders.Add("X-Major", "1");
        http.DefaultRequestHeaders.Add("X-Client", "desktop");
        http.DefaultRequestHeaders.Add("X-Profile", profile);
        http.DefaultRequestHeaders.Add("X-Instance", instance);
    }
    public void Dispose() => http.Dispose();

    async Task CancelSearchAsync(string request)
    {
        try{
            using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(2));
            using var cancel=new HttpRequestMessage(HttpMethod.Delete,"search/requests/"+request);
            cancel.Headers.Add("Request-Id",Guid.NewGuid().ToString("N"));
            using var result=await http.SendAsync(cancel,deadline.Token).ConfigureAwait(false);
        }
        catch(Exception e) when(e is HttpRequestException or OperationCanceledException or ObjectDisposedException){}
    }

    async Task<T> Send<T>(string path, CancellationToken ct, Func<string, object>? body = null,
        string? operation = null, HttpMethod? method = null, byte[]? frame = null)
    {
        var start=System.Diagnostics.Stopwatch.GetTimestamp();
        var request = Guid.NewGuid().ToString("N");
        using var message = new HttpRequestMessage(method ?? (body == null ? HttpMethod.Get : HttpMethod.Post), path);
        message.Headers.Add("Request-Id", request);
        if(Timed!=null)message.Headers.Add("X-Measure","elapsed");
        if (body != null) message.Content = JsonContent.Create(body(request));
        if(frame!=null){
            message.Content=new ByteArrayContent(frame);
            message.Content.Headers.ContentType=new MediaTypeHeaderValue("application/octet-stream");
        }
        if (operation != null) message.Headers.Add("Operation-Id", operation);
        using var limit=CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(path.StartsWith("production/",StringComparison.Ordinal)?TimeSpan.FromMinutes(2):path=="search/references"?TimeSpan.FromSeconds(95):path is "sources/backup" or "projects/inspect" or "projects/plan" or "projects/rehearse" or "projects/verify" or "projects/arm" or "projects/execute" or "projects/status" or "projects/history" or "projects/load" or "projects/activity" or "projects/locate"?TimeSpan.FromMinutes(5):TimeSpan.FromSeconds(8));
        using var registration=path is "lists" or "search/references"?limit.Token.Register(()=>{_=CancelSearchAsync(request);}):default;
        using var response = await http.SendAsync(message, limit.Token).ConfigureAwait(false);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false));
        var value = doc.RootElement;
        if (!response.IsSuccessStatusCode)
        {
            var error = value.GetProperty("error");
            var code=error.GetProperty("code").GetString()!;
            string problem=!IsEnglish?error.GetProperty("message").GetString()!:code switch
            {
                "InvalidInput"=>"Check the input and try again.",
                "CapabilityDenied"=>"This action is unavailable in the current session.",
                "NotVisible"=>"This asset is no longer visible.",
                "ScopeChanged"=>"Sources changed. Reload the list.",
                "ListExpired"=>"This list has expired. Refresh to continue.",
                "OperationMismatch" or "RevisionConflict"=>"The library has changed. Reload to continue.",
                "Busy"=>"Shijing is busy. Please try again later.",
                "Blocked"=>"Check the source files and permissions before continuing.",
                "ProviderUnavailable"=>"Search provider unavailable. Try name search.",
                "Storage"=>"Local storage is unavailable.",
                _=>"Could not complete the local operation."
            };
            throw new CoreError(code,problem);
        }
        if (value.GetProperty("requestId").GetString() != request ||
            value.GetProperty("instanceId").GetString() != instance ||
            (value.TryGetProperty("profileId", out var id) && id.GetString() != profile))
            throw new InvalidDataException(TextOf("资料通道或实例不匹配"));
        var result=value.Deserialize<T>(json) ?? throw new InvalidDataException(TextOf("响应为空"));
        if(Timed!=null)
        {
            double Field(string name)=>ulong.Parse(response.Headers.GetValues(name).Single(),System.Globalization.CultureInfo.InvariantCulture)/1000d;
            var step=path=="lists"?"list":path.StartsWith("lists/")?"page":typeof(T).Name;
            Timed(step,System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds,Field("X-Dispatch-Us"),Field("X-Projection-Us"),Field("X-Filter-Us"));
        }
        return result;
    }

    public Task<Session> ConnectAsync(CancellationToken ct) => Send<Session>("session", ct);
    public Task<CoreState> StateAsync(CancellationToken ct) => Send<CoreState>("state", ct);
    public Task<EventBatch> EventsAsync(string after, CancellationToken ct) =>
        Send<EventBatch>($"events?after={after}&instanceId={instance}", ct);
    public Task<Page> OpenAsync(Search search, CancellationToken ct) =>
        Send<Page>("lists", ct, requestId => new
        {
            requestId, scope = new { search.SourceIds, packs=search.Pack is {} p?new[]{new {p.PackId,p.Generation}}:null },
            filter = new { search.Name, search.Kind, search.MaxHeightMm, search.ExcludeParts, search.Description, search.Folder, search.Ids, search.ObjectsOnly, search.HeightExclusive,
                mode=search.Description?search.Mode:"raw", without=search.Description?search.Without:"",
                excludeIds=search.ExcludeIds??Array.Empty<string>(), search.Reference },
            sort = "nameAsc", limit = 60
        });
    public Task<DirectoryPage> FoldersAsync(string? sourceId,string? folder,bool objectsOnly,CancellationToken ct) =>
        Send<DirectoryPage>("folders",ct,_=>new {sourceId,folder,objectsOnly});
    public Task<ItemPosition> LocateAsync(string listId,string assetId,CancellationToken ct) =>
        Send<ItemPosition>($"lists/{Uri.EscapeDataString(listId)}/positions/{Uri.EscapeDataString(assetId)}",ct);
    public Task<Page> PageAsync(string list, int start, CancellationToken ct) =>
        Send<Page>($"lists/{Uri.EscapeDataString(list)}/pages?start={start}", ct);
    public Task<Detail> DetailAsync(string id, CancellationToken ct) =>
        Send<Detail>($"assets/{Uri.EscapeDataString(id)}", ct);
}
