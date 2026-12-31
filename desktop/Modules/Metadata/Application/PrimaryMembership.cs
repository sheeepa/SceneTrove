using System.Globalization;
using SceneTrove.Kernel;
using SceneTrove.Modules.Catalog.Contracts;
using SceneTrove.Modules.Metadata.Contracts;
using static SceneTrove.Modules.Metadata.Domain.MetadataValues;

namespace SceneTrove.Modules.Metadata.Application;

// Do not turn a shared texture or a reference to another asset into membership.
// A folder decision follows the scanner's stable scope, a fixed pick follows the reviewed revision.
public sealed class PrimaryMembership
{
    readonly Dictionary<string,ProductProfile> profiles;
    readonly Dictionary<string,string?> origins;
    readonly Dictionary<AssetReference,MemberChoice> choices;
    readonly HashSet<string> unapproved=new(StringComparer.Ordinal);
    readonly string library;
    public PrimaryMembership(ProductState state,Inventory view,IReadOnlySet<string>? allowed=null)
    {
        library=view.Stamp.LibraryId;
        profiles=state.Products.ToDictionary(p=>p.Id);
        origins=state.Origins.ToDictionary(x=>x.Pack,x=>x.Product);
        choices=state.Choices.ToDictionary(x=>x.Item);
        var visible=view.Packs.Where(p=>!p.Hidden && !p.Paused && (allowed==null || allowed.Contains(p.Id)))
            .Select(p=>p.Id).ToHashSet();
        foreach(var p in state.Products)
            if(!visible.Contains(p.SourcePack))unapproved.Add(p.Id);
        foreach(var o in state.Origins)
            if(o.Product!=null && !visible.Contains(o.Pack))unapproved.Add(o.Product);
        foreach(var m in state.Choices)
            if(m.Product!=null && !visible.Contains(m.SourcePack))unapproved.Add(m.Product);
    }

    public string? Id(StoredAsset row)
    {
        var selected=choices.GetValueOrDefault(row.Reference(library));
        return selected is {Fixed:true}?selected.Product:origins.GetValueOrDefault(row.PackId);
    }

    public bool Visible(string? id)=>id==null || profiles.ContainsKey(id) && !unapproved.Contains(id);

    public bool ExceptionChanged(PrimaryMembership other,AssetReference item)
    {
        var a=choices.GetValueOrDefault(item);
        var b=other.choices.GetValueOrDefault(item);
        if(a==null || b==null)return a!=b;
        return a!=b with {Exclusions=a.Exclusions} || !a.Exclusions.SequenceEqual(b.Exclusions);
    }

    public bool ProfileChanged(PrimaryMembership other,string? id)
    {
        if(id==null)return false;
        if(!profiles.TryGetValue(id,out var a) || !other.profiles.TryGetValue(id,out var b))return true;
        return a!=b with {Tags=a.Tags} || !a.Tags.SequenceEqual(b.Tags);
    }

    public ProductValues Resolve(StoredAsset item,IEnumerable<string> tags,string? description,bool manual)
    {
        string? id=Id(item);
        var profile=id!=null && Visible(id)?profiles[id]:null;
        var own=choices.GetValueOrDefault(item.Reference(library));
        var hide=own?.Exclusions.ToHashSet(Names)??[];
        var effective=tags.Concat(profile?.Tags.Where(t=>!hide.Contains(t))??[]).Distinct(Names).ToArray();
        return new(profile,own,effective,manual || description!=null?description:
            own?.NoDescription==true?null:profile?.Description);
    }

    public static ProductProfile Normalize(ProductProfile profile)
    {
        Size(profile.Tags,64);
        var tags=profile.Tags.Select(Tag).ToArray();
        Unique(tags);
        var source=Text(profile.Source,1024);
        if(source!=null && (!Uri.TryCreate(source,UriKind.Absolute,out var uri) ||
            uri.Scheme is not ("http" or "https") || uri.UserInfo.Length!=0))throw new ReadFailure("invalid_input");
        var date=Text(profile.Acquired,10);
        Require(date==null || DateOnly.TryParseExact(date,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out _));
        return profile with {Name=Required(profile.Name,160),Tags=tags,Description=Text(profile.Description,4096,true),
            Vendor=Text(profile.Vendor,160),Author=Text(profile.Author,160),Source=source,
            License=Text(profile.License,512),Evidence=Text(profile.Evidence,1024,true),Acquired=date,Notes=Text(profile.Notes,4096,true)};
    }

    public static ProductState Change(ProductState before,Inventory view,string action,StoredAsset[] items,
        ProductProfile? update,StoredAsset? peer,string? label)
    {
        var lookup=new PrimaryMembership(before,view);
        var profiles=before.Products.ToDictionary(p=>p.Id);
        var origins=before.Origins.ToDictionary(o=>o.Pack);
        var choices=before.Choices.ToDictionary(c=>c.Item);
        var first=items[0];
        string? current=lookup.Id(first);
        string Target()=>peer!=null && lookup.Id(peer) is {} id?id:throw new ReadFailure("not_available");
        void Save(MemberChoice entry)
        {
            if(!entry.Fixed && entry.Exclusions.Length==0 && !entry.NoDescription)choices.Remove(entry.Item);
            else choices[entry.Item]=entry;
        }
        MemberChoice Member(StoredAsset row)
        {
            var key=row.Reference(view.Stamp.LibraryId);
            return choices.GetValueOrDefault(key)??new(key,row.PackId,false,null,[],false);
        }
        string NewProduct()
        {
            var id=Guid.NewGuid().ToString("N");
            profiles[id]=Normalize((update??throw new ReadFailure("invalid_input")) with {Id=id,SourcePack=first.PackId});
            return id;
        }
        Require((update!=null)==(action is "share" or "directory" or "create") &&
            (peer!=null)==(action is "assign" or "merge") && (label!=null)==(action is "exclude" or "include"));
        switch(action)
        {
            case "share":
                Require(current!=null && items.Length==1);
                var old=profiles[current!];
                profiles[current!]=Normalize(update! with {Id=current!,SourcePack=old.SourcePack,
                    Author=update.Author??old.Author,Vendor=update.Vendor??old.Vendor,Description=update.Description??old.Description,
                    License=update.License??old.License,Evidence=update.Evidence??old.Evidence,Notes=update.Notes??old.Notes,
                    Source=update.Source??old.Source,Acquired=update.Acquired??old.Acquired});
                break;
            case "directory":
                Require(items.Length==1 && Member(first).Fixed==false);
                origins[first.PackId]=new(first.PackId,NewProduct());
                break;
            case "create":
            case "assign":
                string group=action=="assign"?Target():NewProduct();
                foreach(var row in items)Save(Member(row) with {Fixed=true,Product=group,SourcePack=row.PackId});
                break;
            case "merge":
                string destination=Target();
                Require(items.Length==1 && current!=null && current!=destination);
                foreach(var rule in before.Origins.Where(x=>x.Product==current))
                    origins[rule.Pack]=rule with {Product=destination};
                foreach(var member in before.Choices.Where(x=>x.Product==current))Save(member with {Product=destination});
                break;
            case "dissolve":
                Require(items.Length==1 && current!=null);
                foreach(var rule in before.Origins.Where(x=>x.Product==current))
                    origins[rule.Pack]=rule with {Product=null};
                foreach(var member in before.Choices.Where(x=>x.Product==current))Save(member with {Product=null,Fixed=true});
                break;
            case "loose":
            case "follow":
            case "exclude":
            case "include":
            case "hide_description":
            case "show_description":
                foreach(var row in items)
                {
                    var m=Member(row);
                    if(action is "loose" or "follow")Save(m with {Fixed=action=="loose",Product=null});
                    else if(action is "hide_description" or "show_description")Save(m with {NoDescription=action=="hide_description"});
                    else
                    {
                        var tag=Tag(label!);
                        var list=m.Exclusions.ToHashSet(Names);
                        if(action=="exclude")list.Add(tag);else list.Remove(tag);
                        Require(list.Count<=64);
                        Save(m with {Exclusions=list.Order(Names).ToArray()});
                    }
                }
                break;
            default:throw new ReadFailure("invalid_input");
        }
        Require(profiles.Count<=4096 && choices.Count<=65536 && origins.Count<=4096,"limit_exceeded");
        return new(profiles.Values.ToArray(),origins.Values.ToArray(),choices.Values.ToArray());
    }
}
