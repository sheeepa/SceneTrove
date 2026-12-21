using System.Text.Json;
using System.Text.Json.Serialization;

namespace Shijing.Client;

// A route can be added only by building a new application. No adjacent file,
// profile preference, environment variable or HTTP response can add a host.
public sealed partial class DownloadCatalog
{
    public sealed record Source(string Role,string Region,string Url,string[] RedirectHosts,string Sha256,long Bytes);
    sealed record Catalog(string Version,Source[] Sources);
    readonly Source[] routes;

    public static DownloadCatalog Current()
    {
        using var stream=typeof(DownloadCatalog).Assembly.GetManifestResourceStream("Shijing.ApprovedSources.json");
        if(stream==null)
        {
            var name=typeof(DownloadCatalog).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyMetadataAttribute),false)
                .Cast<System.Reflection.AssemblyMetadataAttribute>().SingleOrDefault(v=>v.Key=="ShijingRepository")?.Value;
            return Direct(name,Path.Combine(AppContext.BaseDirectory,"RuntimePacks"));
        }
        if(stream.Length is <1 or >32768)throw new InvalidDataException();
        var data=JsonSerializer.Deserialize<Catalog>(stream,new JsonSerializerOptions{
            PropertyNamingPolicy=JsonNamingPolicy.CamelCase,RespectNullableAnnotations=true,
            RespectRequiredConstructorParameters=true,UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow
        });
        if(data is not {Version:"1.0.0-beta.15"})throw new InvalidDataException();
        return new(data.Sources);
    }

    static bool Host(string host)=>!string.IsNullOrEmpty(host) && host.Contains('.') && !host.EndsWith('.') &&
        host.All(c=>char.IsAsciiLetterOrDigit(c) || c is '.' or '-') && Uri.CheckHostName(host)==UriHostNameType.Dns &&
        host==host.ToLowerInvariant() && !host.EndsWith(".localhost",StringComparison.Ordinal);
    static bool Endpoint(Uri url)=>url.IsAbsoluteUri && url.Scheme==Uri.UriSchemeHttps && url.IsDefaultPort &&
        !url.IsLoopback && url.UserInfo.Length==0 && url.Fragment.Length==0 && Host(url.IdnHost);
    internal static bool Allows(Source source,Uri destination)=>Endpoint(destination) &&
        (destination.IdnHost==new Uri(source.Url).IdnHost || source.RedirectHosts.Contains(destination.IdnHost,StringComparer.Ordinal));

    public DownloadCatalog(IEnumerable<Source> entries)
    {
        var seen=new HashSet<(string,string)>();
        var valid=new List<Source>();
        foreach(var row in entries)
        {
            if(row==null || row.Region is not ("mainland" or "international") || !seen.Add((row.Role,row.Region)))
                throw new InvalidDataException();
            var pin=ArchivePin.Get(row.Role);
            var name=PackSpec.Get(row.Role).Archive;
            if(row.Bytes!=pin.Bytes || row.Sha256!=pin.Sha256 ||
               !Uri.TryCreate(row.Url,UriKind.Absolute,out var url) || !Endpoint(url) || url.Query.Length>0 ||
               url.AbsoluteUri!=row.Url || !url.AbsolutePath.EndsWith("/"+name,StringComparison.Ordinal) ||
               row.RedirectHosts==null || row.RedirectHosts.Length>5 || row.RedirectHosts.Any(h=>!Host(h)) ||
               row.RedirectHosts.Distinct().Count()!=row.RedirectHosts.Length)
                throw new InvalidDataException();
            valid.Add(row with{RedirectHosts=[..row.RedirectHosts]});
        }
        routes=valid.ToArray();
    }

    internal Source[] For(string role,string region)=>routes.Where(s=>s.Role==role &&
        (region=="auto" || region==s.Region)).ToArray();
}
