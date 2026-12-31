using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using SceneTrove.Adapters.Platform;
using SceneTrove.Kernel;

namespace SceneTrove.StudioHost;

internal sealed partial class ProjectDelivery
{
    // The UE adapter has no catalog access. The user selects a report after a separate
    // editor session has checked the actual mesh, material slot and texture source.
    sealed record EngineInput(string Name,AssetReference Asset,string Sha256,string Rights);
    sealed record ReopenedProject(int Version,string Host,[property:JsonPropertyName("host_version")]string HostVersion,
        string Operation,string Owner,string Target,string Descriptor,string Manifest,string CreatedBy,string ObservedBy,
        string Folder,EngineInput Mesh,EngineInput Texture,string Material,Dictionary<string,string> Packages,
        [property:JsonPropertyName("verified_utc")]long VerifiedUtc,string Event);

    async Task<(Observation Data,string Target)> ReadEngineAsync(FileInfo report,ProjectScope source,CancellationToken ct)
    {
        if(report.Directory is not {Parent:{Name:"SceneTrove",Parent:{Name:"Saved",Parent:{} project}}} directory ||
            report.Name!="reopened.json" || !Guid.TryParseExact(directory.Name,"N",out _) ||
            source.Inputs.Length!=2 || source.Inputs.Count(i=>i.Format=="fbx")!=1 ||
            source.Inputs.Count(i=>i.Format=="png")!=1)throw Unavailable();
        using var root=new ArchiveFiles.Folder(project.FullName);
        var key=$"Saved/SceneTrove/{directory.Name}/reopened.json";
        var bytes=root.Small(key,65536);
        ReopenedProject value;
        try {value=JsonSerializer.Deserialize<ReopenedProject>(bytes,Wire)??throw Unavailable();}
        catch(JsonException) {throw Unavailable();}
        static bool Identifier(string? id)=>Guid.TryParseExact(id,"N",out var value) && value!=Guid.Empty;
        if(value.Version!=1 || value.Host!="ue" || value.HostVersion!="5.9.0" || value.Event!="reopened" ||
            value.Operation!=directory.Name || !Identifier(value.Operation) || !Identifier(value.Owner) ||
            !Identifier(value.CreatedBy) || !Identifier(value.ObservedBy) || value.CreatedBy.Equals(value.ObservedBy,StringComparison.OrdinalIgnoreCase) ||
            value.VerifiedUtc<1 || value.VerifiedUtc>DateTimeOffset.UtcNow.ToUnixTimeSeconds()+60 ||
            value.Packages.Count!=3 || value.Descriptor.Length!=64 || value.Manifest.Length!=64)throw Unavailable();

        // Validate the selection against the exact issued manifest before following any project member.
        owner.Catalog.RequireArchive(source.Stamp,value.Operation,value.Manifest,source.Selected);
        void Validate(EngineInput item,string format)
        {
            var expected=source.Inputs.Single(i=>i.Format==format);
            if(item.Asset!=expected.Item || item.Name!=Path.GetFileNameWithoutExtension(expected.SourceKey) ||
                item.Sha256!=expected.Digest || item.Rights!=expected.Permission || !ArchiveFiles.Key(item.Name))throw Stale();
        }
        Validate(value.Mesh,"fbx");
        Validate(value.Texture,"png");
        string folder="ST_"+value.Mesh.Sha256[..12]+value.Texture.Sha256[..12];
        string material="M_"+value.Mesh.Name;
        if(value.Folder!="/Game/"+folder || value.Material!=material ||
            material.Equals(value.Texture.Name,StringComparison.OrdinalIgnoreCase))throw Stale();
        string file=Path.GetFileName(value.Target);
        if(!ArchiveFiles.Key(file) || file.Length<=9 || !file.EndsWith(".uproject",StringComparison.OrdinalIgnoreCase) ||
            value.Target.Replace('/',Path.DirectorySeparatorChar)!=Path.Combine(root.Name,file))throw Unavailable();
        async Task Verify(string name,string? expected)
        {
            await using var stream=root.Open(name);
            if(stream.Length is <1 or >67108864 || expected is not {Length:64} ||
                Convert.ToHexStringLower(await SHA256.HashDataAsync(stream,ct))!=expected)throw Stale();
        }
        await Verify(file,value.Descriptor);
        foreach(string name in new[]{value.Mesh.Name,value.Texture.Name,material})
        {
            if(!value.Packages.TryGetValue(name,out var expected))throw Stale();
            await Verify($"Content/{folder}/{name}.uasset",expected);
        }
        string target=Path.Combine(root.Name,file);
        var identity=ArchivePreflight.Hash(Encoding.UTF8.GetBytes(target.ToLowerInvariant()));
        var evidence=ArchivePreflight.Hash(bytes);
        string action=value.Owner==value.Operation?"create":"reuse";
        Item Row(EngineInput item,string kind,string format)=>new(item.Asset.LibraryId+"/"+item.Asset.AssetId,
            item.Name,value.Owner,action,item.Asset,item.Sha256,
            JsonSerializer.SerializeToElement(new {kind,folder=value.Folder,evidence}),format);
        if(!bytes.AsSpan().SequenceEqual(root.Small(key,65536)))throw Stale();
        return (new(1,identity,value.Operation,"ue",value.HostVersion,value.Manifest,value.Descriptor,
            [Row(value.Mesh,"mesh","fbx"),Row(value.Texture,"image","png")],value.VerifiedUtc,"reopened"),target);
    }
}
