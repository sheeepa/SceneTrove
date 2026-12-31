using SceneTrove.Adapters.Platform;
using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;
using SceneTrove.Modules.Delivery.Contracts;

namespace SceneTrove.StudioHost;

// Raw package locations come from the reader, not from the position in the library.
// Engine module names are requirements to check in the editor, never files to fetch or execute.
internal sealed record PackageEntry(string Name,string Mount,string Class,string[] Modules);
internal sealed record NativeSet(bool WholeGroup,PackageEntry[] Entries)
{
    internal static bool Module(string name)=>name.StartsWith("/Script/",StringComparison.Ordinal) &&
        name.Length is >8 and <=120 && name[8..].All(c=>char.IsAsciiLetterOrDigit(c) || c=='_');
    internal static bool Mount(string? key)=>key is {Length:>6 and <200} &&
        key.StartsWith("/Game/",StringComparison.Ordinal) && ArchiveFiles.Key(key[6..]) &&
        key[6..].Split('/').All(n=>n.Length<=60 && n.All(c=>char.IsLetterOrDigit(c) || c=='_'));

    public static NativeSet Prepare(ManagedSession owner,ProjectScope scope,bool whole)
    {
        var view=owner.Catalog.Snapshot();
        if(view.Stamp!=scope.Stamp || scope.Inputs.Length is <1 or >64 ||
           scope.Inputs.Sum(s=>s.Bytes)>(128L<<20))throw new ReadFailure("stale_snapshot");
        var items=view.Assets.ToDictionary(a=>a.Reference(owner.LibraryId));
        var entries=new List<PackageEntry>();
        var modules=new Dictionary<string,string[]>();
        foreach(var row in scope.Inputs)
        {
            if(row.Format!="uasset" || row.Bytes is <1 or >(64L<<20) || row.Permission.Length!=64 ||
                row.Blockers.Length!=0 || !items.TryGetValue(row.Item,out var item) ||
                owner.Catalog.Facts(item) is not {Status:"matched",Unreal:{Scripted:false,Engine:"5.9.0"} facts} ||
                !Mount(facts.Raw) || row.Package!=facts.Raw ||
                facts.Exported is not ("StaticMesh" or "Material" or "Texture2D") ||
                facts.Registered!="/Script/Engine."+facts.Exported ||
                facts.Registrations!=1 || facts.Soft.Length!=0 ||
                Path.GetFileNameWithoutExtension(row.SourceKey)!=facts.Raw.Split('/')[^1] ||
                (scope.Selected.Contains(row.Item) && facts.Exported!="StaticMesh"))
                throw new ReadFailure("unsupported_file");
            if(facts.Hard.Any(key=>!Module(key) && !Mount(key)))throw new ReadFailure("incomplete_dependencies");
            modules.Add(row.SourceKey,facts.Hard.Where(Mount).Distinct().Order().ToArray());
            entries.Add(new(row.SourceKey,facts.Raw,facts.Exported,
                facts.Hard.Where(Module).Distinct().Order(StringComparer.Ordinal).ToArray()));
        }
        var indexed=entries.ToDictionary(r=>r.Name,r=>r.Mount);
        if(indexed.Values.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=indexed.Count ||
            scope.Inputs.Any(x=>!x.Needs.All(indexed.ContainsKey) ||
                !x.Needs.Select(n=>indexed[n]).Distinct().Order().SequenceEqual(modules[x.SourceKey])))
            throw new ReadFailure("incomplete_dependencies");
        if(whole)
        {
            var packs=scope.Selected.Select(a=>items[a].PackId).ToHashSet();
            // A whole-group claim cannot omit an unselected companion or an unfamiliar member.
            if(view.Assets.Any(a=>packs.Contains(a.PackId) &&
                    !scope.Inputs.Any(i=>i.Item==a.Reference(owner.LibraryId))))throw new ReadFailure("incomplete_dependencies");
        }
        return new(whole,entries.ToArray());
    }

    internal void Validate(ArchiveContents archive)
    {
        if(archive.Binding?.Endpoint is not {Host:"ue",Preset:"ue-static-v2"} ||
            Entries is not {Length:>=1 and <=64} || Entries.Length!=archive.Files.Length ||
            Entries.Any(e=>e==null || !Mount(e.Mount) || e.Modules is not {Length:>0 and <=128} ||
                e.Modules.Any(s=>string.IsNullOrEmpty(s) || !Module(s)) ||
                e.Class is not ("StaticMesh" or "Material" or "Texture2D") ||
                !archive.Files.Any(f=>f.Name==e.Name && f.Name.EndsWith(".uasset",StringComparison.OrdinalIgnoreCase) &&
                    (!f.Selected || e.Class=="StaticMesh"))) ||
            Entries.DistinctBy(e=>e.Name).Count()!=Entries.Length ||
            Entries.DistinctBy(e=>e.Mount,StringComparer.OrdinalIgnoreCase).Count()!=Entries.Length)
            throw new ReadFailure("invalid_archive");
    }
}
