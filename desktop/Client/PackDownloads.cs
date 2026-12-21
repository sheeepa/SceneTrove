using System.Net;
using System.Net.Http.Headers;
using Shijing.Contracts;

namespace Shijing.Client;

// Download transport knows only the pinned component, never a query or library contents.
public sealed partial class PackDownloads:IPackDownloads
{
    readonly DownloadCatalog catalog;
    readonly string cache;
    readonly string library;
    readonly Func<HttpMessageHandler> handler;
    readonly Func<DriveInfo,long> space;
    const long Margin=512L*1024*1024;

    public PackDownloads(string account,string library,DownloadCatalog catalog,Func<HttpMessageHandler>? handler=null,Func<DriveInfo,long>? space=null)
    {
        this.library=library;
        this.space=space??(drive=>drive.AvailableFreeSpace);
        this.catalog=catalog;
        cache=Path.Combine(account,"Shijing","ComponentCache");
        this.handler=handler??(()=>new SocketsHttpHandler {
            AllowAutoRedirect=false,UseCookies=false,AutomaticDecompression=DecompressionMethods.None,
            Credentials=null,ConnectTimeout=TimeSpan.FromSeconds(12),MaxResponseHeadersLength=32
        });
    }
    public DownloadPlan Plan(string role,string region)
    {
        if(region is not ("auto" or "mainland" or "international"))throw new InvalidDataException();
        var pin=ArchivePin.Get(role);
        var slots=new TransferCache(cache,pin);
        if(catalog.Separated && role!="Accelerator")return DirectPlan(pin,region,slots);
        var cached=slots.Complete;
        var prior=cached?pin.Bytes:slots.Staged();
        var hosts=catalog.For(role,region).SelectMany(s=>s.RedirectHosts.Prepend(new Uri(s.Url).IdnHost)).Distinct().ToArray();
        var first=new DriveInfo(Path.GetPathRoot(cache)!);
        var second=new DriveInfo(Path.GetPathRoot(library)!);
        bool same=first.Name.Equals(second.Name,StringComparison.OrdinalIgnoreCase);
        var left=pin.Bytes-prior;
        var install=PackSpec.Get(role).Bytes;
        long need=cached?0:left+pin.Bytes;
        // Joining parts temporarily needs another archive. These parts are released before installation.
        var peak=same?Math.Max(need,left+install):need;
        bool room=space(first)>=peak+Margin && space(second)>=install+Margin;
        return new(role,region,hosts,pin.Bytes,prior,peak,install,same,room,cached);
    }

    public Task<long> ClearAsync(string role,CancellationToken token)=>Task.Run(()=>
    {
        var slots=new TransferCache(cache,ArchivePin.Get(role));
        using var lease=slots.Lock();
        var cleared=slots.Clear(token);
        if(catalog.Separated)foreach(var file in DirectPins.Files(role))
        {
            var part=new TransferCache(Path.Combine(cache,"Parts"),file.Pin(role),file);
            using var partLock=part.Lock();
            cleared+=part.Clear(token);
        }
        return cleared;
    },token);

    public Task<PackFile> FetchAsync(DownloadPlan request,IProgress<TransferProgress> progress,CancellationToken token)=>
        Task.Run(()=>Fetch(request,progress,token),token);

    async Task<PackFile> Fetch(DownloadPlan requested,IProgress<TransferProgress> progress,CancellationToken token)
    {
        var pin=ArchivePin.Get(requested.Role);
        var slots=new TransferCache(cache,pin);
        var routes=catalog.For(pin.Role,requested.Region);
        if(requested.Hosts.Length==0)throw new InvalidDataException();
        using var lease=slots.Lock();
        var plan=Plan(pin.Role,requested.Region);
        if(!plan.Hosts.SequenceEqual(requested.Hosts) || plan.Bytes!=requested.Bytes || !plan.EnoughSpace ||
           plan.Stored<requested.Stored)throw new IOException();
        if(catalog.Separated)
        {
            if(plan.Cached)
            {
                if(slots.Reuse(token) is {} valid)return valid;
                slots.RejectCache(0,true);
                throw new InvalidDataException();
            }
            return await Combine(plan,pin,slots,progress,token);
        }
        return await Receive(pin,slots,routes,plan.Stored,progress,token);
    }

    async Task<PackFile> Receive(ArchivePin pin,TransferCache slots,DownloadCatalog.Source[] routes,
        long stored,IProgress<TransferProgress> progress,CancellationToken token)
    {
        if(routes.Length==0)throw new InvalidDataException();
        var buffer=new byte[PackBlocks.Width];
        progress.Report(new("checking","",0,pin.Bytes,0));
        if(slots.Reuse(token) is {} available)return available;
        long ready=slots.Resume(buffer,token);
        if(ready<stored)
        {
            slots.RejectCache(ready,slots.Complete);
            throw new InvalidDataException();
        }
        long received=0;
        long lastReport=Environment.TickCount64;
        Exception? last=null;
        using var client=new HttpClient(handler()){Timeout=Timeout.InfiniteTimeSpan};
        foreach(var route in routes)
        {
            if(ready==pin.Bytes)break;
            token.ThrowIfCancellationRequested();
            var uri=new Uri(route.Url);
            try
            {
                using var limit=CancellationTokenSource.CreateLinkedTokenSource(token);
                using var response=await Open(client,route,uri,ready,limit);
                var host=response.RequestMessage?.RequestUri?.IdnHost??uri.IdnHost;
                long start=Validate(response,ready,pin.Bytes);
                progress.Report(new(start<ready?"restart":"downloading",host,start,pin.Bytes,received));
                await using var body=await response.Content.ReadAsStreamAsync(limit.Token);
                long offset=start;
                while(offset<pin.Bytes)
                {
                    int length=(int)Math.Min(PackBlocks.Width,pin.Bytes-offset);
                    int used=0;
                    while(used<length)
                    {
                        limit.CancelAfter(TimeSpan.FromSeconds(24));
                        int n=await body.ReadAsync(buffer.AsMemory(used,length-used),limit.Token);
                        if(n==0)throw new EndOfStreamException();
                        used+=n;
                        received+=n;
                        if(used<length && Environment.TickCount64-lastReport>220)
                        {
                            progress.Report(new("downloading",host,offset+used,pin.Bytes,received));
                            lastReport=Environment.TickCount64;
                        }
                    }
                    limit.CancelAfter(Timeout.InfiniteTimeSpan);
                    token.ThrowIfCancellationRequested();
                    if(offset+length==pin.Bytes)
                    {
                        limit.CancelAfter(TimeSpan.FromSeconds(24));
                        if(await body.ReadAsync(buffer.AsMemory(length-1,1),limit.Token)!=0)throw new InvalidDataException();
                        limit.CancelAfter(Timeout.InfiniteTimeSpan);
                    }
                    slots.Accept((int)(offset/PackBlocks.Width),buffer.AsSpan(0,length),offset<ready);
                    offset+=length;
                    ready=Math.Max(ready,offset);
                    progress.Report(new("downloading",host,offset,pin.Bytes,received));
                }
            }
            catch(Exception) when(token.IsCancellationRequested){throw new OperationCanceledException(token);}
            catch(Exception e) when(!token.IsCancellationRequested &&
                e is IOException or HttpRequestException or OperationCanceledException or InvalidDataException)
            {
                last=e;
                if(ready<pin.Bytes && route!=routes[^1])
                    progress.Report(new("switching",uri.IdnHost,ready,pin.Bytes,received));
            }
        }
        token.ThrowIfCancellationRequested();
        if(ready!=pin.Bytes)throw new IOException(TextOf("下载未完成，已保留核验通过的部分。"),last);
        return slots.Finish(buffer,n=>progress.Report(new("assembling","",n,pin.Bytes,received)),token);
    }

    static async Task<HttpResponseMessage> Open(HttpClient client,DownloadCatalog.Source source,Uri address,
        long offset,CancellationTokenSource limit)
    {
        for(int i=0;i<5;i++)
        {
            if(!DownloadCatalog.Allows(source,address))throw new InvalidDataException();
            using var request=new HttpRequestMessage(HttpMethod.Get,address);
            if(offset>0)request.Headers.Range=new RangeHeaderValue(offset,null);
            request.Headers.AcceptEncoding.Add(new StringWithQualityHeaderValue("identity"));
            request.Headers.UserAgent.ParseAdd("Shijing/1.0");
            limit.CancelAfter(TimeSpan.FromSeconds(24));
            var response=await client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,limit.Token);
            if((int)response.StatusCode is not (301 or 302 or 303 or 307 or 308))return response;
            using(response)
            {
                var location=response.Headers.Location??throw new InvalidDataException();
                address=new Uri(address,location);
            }
        }
        throw new InvalidDataException();
    }

    static long Validate(HttpResponseMessage response,long offset,long length)
    {
        var headers=response.Content.Headers;
        if(headers.ContentEncoding.Any(v=>!v.Equals("identity",StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException();
        if(response.StatusCode==HttpStatusCode.PartialContent)
        {
            var range=headers.ContentRange;
            if(range?.Unit!="bytes" || range.From!=offset || range.To!=length-1 || range.Length!=length)
                throw new InvalidDataException();
        }
        else if(response.StatusCode==HttpStatusCode.OK && headers.ContentRange==null)offset=0;
        else throw new HttpRequestException();
        if(headers.ContentLength is long size && size!=length-offset)throw new InvalidDataException();
        return offset;
    }
}
