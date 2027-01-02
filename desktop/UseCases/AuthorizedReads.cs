using System.Text;
using System.Text.Json;
using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;
using SceneTrove.Modules.Catalog.Contracts;
using SceneTrove.Modules.Library.Contracts;
using SceneTrove.Modules.Search.Contracts;

namespace SceneTrove.UseCases;

// One instance per approved connection. Tool output is projected from an explicit allowlist.
public sealed partial class AuthorizedReads(ReadSnapshot snapshot, IReadScope scope, ICatalogReader catalog,
    ISearchReader search, IPreviewQuery preview, TimeProvider clock,ApprovedOrganization.Connection? operations=null,
    Func<CatalogStamp,CancellationToken,Task>? backup=null,IReferenceReview? references=null,ApprovedMove? move=null,ApprovedSheet? sheet=null,AppBuildInfo? build=null,
    ApprovedProject? project=null,Func<AssetReference,CatalogStamp,HostEvidence[]>? hostHistory=null,bool deepReview=false,IndexSchedule? tasks=null,byte[]? referenceImage=null,ApprovedComparison? comparison=null,WorkspaceRequests? workspace=null,StudioAccess? studio=null)
{
    readonly ReadHandles handles = new(scope.Allowed, clock);
    public string? OriginalAccess=>project?.Original?.Action;

    static ReadReply Data<T>(T value) => new(Data: JsonSerializer.SerializeToElement(value));

    static string? Label(string? text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.IndexOfAny(['/', '\\', ':']) >= 0 ||
            text.Any(c => char.IsControl(c) || char.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.Format))
            return null;
        return text.Length > 160 ? string.Concat(text.EnumerateRunes().Take(128)) : text;
    }

    // UE object paths are virtual. Expose only a validated object label, never an arbitrary path.
    static string? HostTarget(HostEvidence entry)
    {
        if(entry.Host!="ue")return Label(entry.ObjectName);
        string[] parts=entry.ObjectName.Split('/');
        if(parts.Length<3 || parts[0]!="" || parts[1]!="Game" ||
            parts[2..^1].Any(p=>p.Length is <1 or >60 || p.Any(c=>!char.IsLetterOrDigit(c) && c!='_')) ||
            parts[^1].Split('.') is not [var name,var repeated] ||
            name!=repeated || name.Length is <1 or >60 || name.Any(c=>!char.IsLetterOrDigit(c) && c!='_'))
            return null;
        return name;
    }

    public sealed record Prepared(ReadReply Reply, CatalogStamp Stamp, SearchVersion Index, bool IsPreview,bool Comparison=false,bool Original=false,string? ProjectId=null);

    public async Task CheckBeforeSendAsync(Prepared prepared, CancellationToken ct)
    {
        if(prepared.ProjectId is {} id)(studio?.CheckProject??throw new ReadFailure("not_available"))(id);
        if(prepared.Original)(project?.Original??throw new ReadFailure("not_available")).Recheck();
        if(prepared.Comparison)await (comparison??throw new ReadFailure("not_available")).Recheck(ct);
        if (prepared.Index != await search.IndexAsync(ct)) throw new ReadFailure("stale_snapshot");
        await snapshot.FinishAsync(prepared.Stamp, ct, prepared.IsPreview);
    }

    public async Task<Prepared> ExecuteAsync(ReadCall request, CancellationToken ct)
    {
        if (!scope.Restricted) throw new ReadFailure("not_available");
        bool needsPreview = request.Tool is "get_preview" or "studio_view" ||
            request is { Tool:"search_assets", Action:"alternatives" };
        var stamp = await snapshot.StartAsync(ct, needsPreview);
        var allowed = await snapshot.PacksAsync(stamp, ct);
        var index = await search.IndexAsync(ct);
        EditorScope? editor=null;
        if(request.ProjectId is {} projectId)
        {
            if(request.Tool!="search_assets" || request.Action=="across" ||
                !Granted(StudioGrant.Navigate) || studio?.Project==null || studio.CheckProject==null)
                throw new ReadFailure("not_available");
            editor=await studio.Project(projectId,allowed.Select(p=>p.Key).ToArray(),ct);
            if(editor.Stamp!=stamp || editor.Members.Length==0)throw new ReadFailure("not_available");
        }
        if(request is {Tool:"search_assets",Action:"across"})
        {
            var result=await AcrossAsync(request,stamp,allowed,ct);
            return new(result,stamp,index,false,true);
        }
        var filter = JsonSerializer.Serialize(request with { Cursor = null, Limit = null });
        var cursor = handles.Continue(request.Cursor,filter,stamp,index,
            request.Tool=="search_assets" && request.Mode is null or "name");
        var limit = request.Limit ?? 8;
        if (limit is < 1 or > 24) throw new ReadFailure("invalid_input");
        var response = request.Tool switch
        {
            "library_status" => Data(new
            {
                ready = true, workspace_request=workspace!=null, application=build,
                workspace_automatic=workspace?.Automatic==true,
                studio_ue=Granted(StudioGrant.Navigate),studio_query=Granted(StudioGrant.Read),studio_edit=Granted(StudioGrant.Edit),
                studio_view=Granted(StudioGrant.Render),studio_manage=Granted(StudioGrant.Manage), modes = index.Index == null ? new[] { "name" } : deepReview ? ["name", "fast", "deep"] : ["name", "fast"],
                deep_review=deepReview,model_jobs=tasks!=null,reference_search=referenceImage!=null,compare_libraries=comparison!=null,
                index_state = index.Index == null ? (index.Running ? "building" : "unavailable")
                    : index.Partial ? "partial" : "available",
                coverage = (int?)null, organize=operations?.Organize==true, check_export=operations?.CheckExport==true,
                file_plan=project?.Original==null?null:project.Ticket,file_action=OriginalAccess,
                project_plan=project?.Original==null?project?.Ticket:null,project_trial=project?.Trial,host_action=project?.HostAction,metadata_plan=sheet?.Ticket,metadata_import=sheet?.Import,migration_plan=move?.PlanId,backup_library=backup!=null, link_assets=operations?.Links!=null, selection_basket=operations?.Basket!=null,
                save_collection=operations?.Basket?.SaveCollection==true,organize_pack=operations?.Products!=null
            }),
            "studio_ue" or "studio_query" or "studio_edit" or "studio_view" or "studio_manage" =>
                await StudioAsync(request,stamp,allowed,ct),
            "workspace_request" when workspace!=null =>
                await workspace.SubmitAsync(request,stamp,allowed,snapshot,handles,ct),
            "workspace_request" => throw new ReadFailure("not_available"),
            "link_assets" when operations?.Links is {} links =>
                await links.ExecuteAsync(request,handles.Lookup(request.AssetId,request.Revision),
                    handles.Lookup(request.PeerId,request.PeerRevision),stamp,ct),
            "link_assets" => throw new ReadFailure("not_available"),
            "organize_pack" => await ProductsAsync(request,stamp,ct),
            "selection_basket" => Basket(request,stamp,index,filter,cursor,limit,ct),
            "model_jobs" => await ModelJobsAsync(request,stamp,ct),
            "backup_library" => await BackupAsync(request,stamp,ct),
            "read_approved_file" => await ReadOriginalAsync(request,stamp,ct),
            "review_delivery" or "simulate_delivery" or "host_exchange" => await DeliveryAsync(request,stamp,ct),
            "exchange_metadata" => await ExchangeAsync(request,stamp,ct),
            "create_migration_zip" => await MigrateAsync(request,stamp,ct),
            "list_packs" => Packs(allowed, stamp, index, filter, cursor?.Offset ?? 0, limit),
            "search_assets" => await FindAsync(request, stamp, index, allowed, filter, cursor, limit, ct,editor),
            "get_asset" => await DetailAsync(request, stamp, ct),
            "get_preview" => await ImageAsync(request, stamp, index, ct),
            "organize_asset" or "check_export" when operations!=null =>
                await operations.ExecuteAsync(request,handles.Lookup(request.AssetId,request.Revision),stamp,ct),
            _ => throw new ReadFailure("invalid_input")
        };
        ct.ThrowIfCancellationRequested();
        if(request.Tool is "exchange_metadata" or "model_jobs" or "studio_edit" or "studio_manage")
        {
            stamp=await snapshot.StartAsync(ct);
            index=await search.IndexAsync(ct);
        }
        if (request.Tool is "organize_asset" or "link_assets" or "organize_pack")
        {
            stamp=await snapshot.StartAsync(ct);
            if(request.Tool=="organize_pack" && request.Action=="apply")index=await search.IndexAsync(ct);
            await snapshot.ResolveAsync(handles.Lookup(request.AssetId,request.Revision),stamp,ct);
            if(request.Tool=="link_assets") await snapshot.ResolveAsync(handles.Lookup(request.PeerId,request.PeerRevision),stamp,ct);
        }
        return new(response, stamp, index, needsPreview, Original:request.Tool=="read_approved_file",ProjectId:request.ProjectId);
    }

    async Task<ReadReply> DeliveryAsync(ReadCall request,CatalogStamp stamp,CancellationToken ct)
    {
        if(project?.Original!=null)throw new ReadFailure("not_available");
        if(project?.HostAction is {} action)
        {
            if(request!=new ReadCall("host_exchange",PlanId:project.Ticket,Action:action))
                throw new ReadFailure("not_available");
            await snapshot.FinishAsync(stamp,ct);
            var receipt=await project.Execute(ct);
            await snapshot.FinishAsync(stamp,ct);
            if(receipt.Simulated || receipt.Operation!=project.Ticket)throw new ReadFailure("operation_mismatch");
            return Data(new {state=receipt.State,plan_id=project.Ticket,files=receipt.Added,
                reused=receipt.Reused,host_write=false,simulated=false});
        }
        if(project==null || request!=new ReadCall(project.Trial?"simulate_delivery":"review_delivery",PlanId:project.Ticket))
            throw new ReadFailure("not_available");
        await snapshot.FinishAsync(stamp,ct);
        var proof=await project.Execute(ct);
        await snapshot.FinishAsync(stamp,ct);
        if(!proof.Simulated || proof.Operation!=project.Ticket)throw new ReadFailure("operation_mismatch");
        if(project.Trial)return Data(new {state=proof.State,plan_id=proof.Operation,added=proof.Added,
            reused=proof.Reused,retained=proof.Blocked,pending=proof.Unknown,simulated=true,imported=false});
        return Data(new {state=proof.State,plan_id=proof.Operation,blocked=proof.Blocked,simulated=true,imported=false});
    }

    async Task<ReadReply> ExchangeAsync(ReadCall request,CatalogStamp stamp,CancellationToken ct)
    {
        if(sheet==null || request!=new ReadCall("exchange_metadata",PlanId:sheet.Ticket))
            throw new ReadFailure("not_available");
        await snapshot.FinishAsync(stamp,ct);
        var verified=await sheet.Execute(ct);
        ct.ThrowIfCancellationRequested();
        if(verified.Ticket!=sheet.Ticket || verified.Import!=sheet.Import)throw new ReadFailure("operation_mismatch");
        return Data(new {state="verified",plan_id=verified.Ticket,imported=verified.Import,count=verified.Count});
    }

    async Task<ReadReply> MigrateAsync(ReadCall request,CatalogStamp stamp,CancellationToken ct)
    {
        if(move==null || request!=new ReadCall("create_migration_zip",PlanId:move.PlanId))
            throw new ReadFailure("not_available");
        await snapshot.FinishAsync(stamp,ct);
        await move.Execute(ct);
        return Data(new {state="verified",plan_id=move.PlanId});
    }

    async Task<ReadReply> BackupAsync(ReadCall request,CatalogStamp stamp,CancellationToken ct)
    {
        if (backup==null || request!=new ReadCall("backup_library")) throw new ReadFailure("not_available");
        await snapshot.FinishAsync(stamp,ct);
        await backup(stamp,ct);
        return Data(new {state="verified",originals=false});
    }

    ReadReply Packs(CatalogPack[] allowed, CatalogStamp stamp, SearchVersion index, string filter, int offset, int limit)
    {
        var packs = allowed.Skip(offset).Take(limit).Select(p => new
        {
            pack_id = handles.Pack(p.Key), name = Label(p.Name),
            boundary = p.Boundary is "manual" or "ue_sections" or "ue_project" or "model_variants" or
                    "content" or "model" or "folder" ? p.Boundary : null,
                revision = p.Key.Generation, selectable = p.Selectable, offline_checked_utc_ms=p.OfflineCheckedUtc
        }).ToArray();
        return Data(new { packs, next_cursor = handles.Next(filter, stamp, index, null, offset + packs.Length, allowed.Length) });
    }

    async Task<ReadReply> DetailAsync(ReadCall request, CatalogStamp stamp, CancellationToken ct)
    {
        var asset = handles.Lookup(request.AssetId, request.Revision);
        var (item, pack) = await snapshot.ResolveAsync(asset, stamp, ct);
        if (request.Action=="usage")
        {
            if(hostHistory==null || !snapshot.CanUseInputs(asset,stamp,ct))throw new ReadFailure("not_available");
            var history=hostHistory(asset,stamp);
            return Data(new {historical=true,live=false,entries=history.Select(h=>new {
                operation=h.Operation,host=h.Host,version=Label(h.Version),target=HostTarget(h),
                project_ref=h.Project is {Length:64} && h.Project.All(char.IsAsciiHexDigit)?h.Project[..10]:null,
                format=h.Format,action=h.Action,verified_utc=h.VerifiedUtc})});
        }
        if (request.Action=="links")
        {
            if (references==null) throw new ReadFailure("not_available");
            var links=await references.ReferencesAsync(asset,stamp,scope.Allowed,ct);
            object Link(FileReference r)
            {
                var key=scope.Allowed.SingleOrDefault(p=>p.PackId==r.Pack);
                if (key==default || r.Asset.LibraryId!=stamp.LibraryId) throw new ReadFailure("not_available");
                var handle=handles.Expose(r.Asset);
                return new {asset_id=handle.Id,revision=handle.Revision,pack_id=handles.Pack(key),name=Label(r.Name),
                    role=Label(r.Role),kind=Label(r.Kind),format=Label(r.Format),depth=r.Depth};
            }
            return Data(new
            {
                coverage="known_authorized_only",
                limited=links.Partial || links.Inputs.Length>24 || links.Consumers.Length>24 || links.Shared.Length>8 ||
                    links.Shared.Any(s=>s.Consumers.Length>8) || links.Representations.Length>24,
                inputs=links.Inputs.Take(24).Select(Link),used_by=links.Consumers.Take(24).Select(Link),
                shared=links.Shared.Take(8).Select(s=>new {input=Link(s.File),consumers=s.Consumers.Take(8).Select(Link)}),
                representations=links.Representations.Take(24).Select(Link)
            });
        }
        if (request.Action!=null) throw new ReadFailure("invalid_input");
        var facts = await catalog.FactsAsync(item, ct);
        bool permitted=snapshot.CanUseInputs(asset,stamp,ct);
        return Data(new
        {
            asset_id = request.AssetId, revision = request.Revision, name = Label(item.Name),
            pack_id = handles.Pack(pack!.Key), pack_name = Label(pack.Name), kind = item.Kind, form = item.Form,
            offline_checked_utc_ms=item.OfflineCheckedUtc, components = item.Components, height_mm = item.HeightMm, x_mm = facts?.WidthMm, y_mm = facts?.DepthMm,
            material_slots = facts?.MaterialSlots, triangles = facts?.Triangles, format = Label(facts?.Format),
            main_color=permitted && item.MainColor!=null?new {family=item.MainColor,hex=item.Hex,source=item.ColorSource,
                space=item.ColorSpace,version=item.ColorVersion}:null,
            missing_references = permitted?facts?.MissingReferences:null, evidence = new
            {
                height = item.HeightMm == null ? "unknown" : "catalog", license = "unknown"
            }
        });
    }

    sealed record ViewProof(AssetReference Asset,CatalogStamp Stamp,SearchVersion Index,string View,DateTimeOffset End);
    readonly Dictionary<string,ViewProof> matchedViews=[];
    string? ViewHandle(AssetReference asset,string[]? reasons,CatalogStamp stamp,SearchVersion index)
    {
        if(preview is not PreviewQuery { HasMatchedView:true } || index.Index==null ||
            reasons?.FirstOrDefault(v=>v is "source_preview" or "orbit_0" or "orbit_120" or "orbit_240") is not {} view)
            return null;
        lock(matchedViews)
        {
            if(matchedViews.Count>=256)matchedViews.Remove(matchedViews.First().Key);
            var id=Guid.NewGuid().ToString("N");
            matchedViews[id]=new(asset,stamp,index,view,clock.GetUtcNow().AddMinutes(2));
            return id;
        }
    }

    async Task<ReadReply> ImageAsync(ReadCall request,CatalogStamp stamp,SearchVersion index,CancellationToken ct)
    {
        var asset = handles.Lookup(request.AssetId, request.Revision);
        PreviewResult result;
        if(request.PlanId is {} handle)
        {
            ViewProof proof;
            lock(matchedViews)
                proof=matchedViews.GetValueOrDefault(handle)??throw new ReadFailure("not_available");
            if(proof.Asset!=asset || preview is not PreviewQuery reader)throw new ReadFailure("not_available");
            if(proof.End<=clock.GetUtcNow() || proof.Stamp!=stamp || proof.Index!=index)throw new ReadFailure("stale_snapshot");
            result=await reader.ReadViewAsync(asset,PreviewSize.Remote,proof.View,ct);
            if(proof.End<=clock.GetUtcNow())throw new ReadFailure("stale_snapshot");
        }
        else result = await preview.ReadAsync(asset, PreviewSize.Remote, ct);
        return result.Problem == null ? new(Png: result.Png) : new(result.Problem);
    }

    internal static SearchRequest Restrict(ReadCall call, CatalogPack[] granted, Func<PackKey,string> packId)
    {
        string mode = call.Mode ?? "name";
        if (call.Query == null || Encoding.UTF8.GetByteCount(call.Query) > 512 || call.Query.Any(char.IsControl) ||
            mode is not ("name" or "fast" or "deep") || mode!="name" && call.Action is not ("alternatives" or "picture") && string.IsNullOrWhiteSpace(call.Query) ||
            call.MaxWidthMm<=0 || call.FileFormat is {} format && (format.Length is 0 or >16 || !format.All(char.IsAsciiLetterOrDigit)) ||
            call.MainColor is not (null or "black" or "white" or "gray" or "red" or "brown" or "orange" or "yellow" or
                "green" or "cyan" or "blue" or "purple" or "pink") || call.Action is not (null or "facets" or "alternatives" or "picture") ||
            call.Action=="picture" && mode!="fast" ||
            (call.Action=="alternatives" ? mode!="fast" || call.AssetId==null || call.Revision==null :
                call.AssetId!=null || call.Revision!=null) ||
            call.Action=="facets" && (mode!="name" || call.Cursor!=null) ||
            call.MaxHeightMm <= 0 || call.Kind is not (null or "staticMesh" or "blueprint" or "model" or "image") ||
            call.Without is {} without && (mode == "name" || string.IsNullOrWhiteSpace(without) ||
                without.Any(char.IsControl) || Encoding.UTF8.GetByteCount(without) > 512) ||
            call.PackIds is { Length: 0 or > 128 }) throw new ReadFailure("invalid_input");
        var keys = granted.Select(p => p.Key).Where(key => call.PackIds == null ||
            call.PackIds.Contains(packId(key))).ToArray();
        if (keys.Length is < 1 or > 128 || call.PackIds != null && keys.Length != call.PackIds.Length)
            throw new ReadFailure("not_available");
        return new(call.Query,mode,keys,call.Kind,call.MaxHeightMm,call.Without,call.MaxWidthMm,
            call.MainColor,call.FileFormat,granted.Select(p=>p.Key.PackId).ToArray(),call.Action=="facets");
    }

    async Task<ReadReply> FindAsync(ReadCall request, CatalogStamp stamp, SearchVersion index,
        CatalogPack[] available, string filter, ReadHandles.Cursor? cursor, int limit, CancellationToken ct,EditorScope? editor)
    {
        if(request.Mode=="deep" && !deepReview)throw new ReadFailure("not_available");
        var criteria = Restrict(request, available, handles.Pack);
        HashSet<AssetReference>? projectMembers=null;
        if(editor!=null)
        {
            var selected=criteria.Packs.ToHashSet();
            projectMembers=editor.Members.Where(x=>(x.Entry || request.Mode is null or "name") && selected.Contains(x.Pack)).Select(x=>x.Asset).ToHashSet();
            criteria=criteria with {ProjectItems=projectMembers.Select(x=>x.AssetId).ToArray()};
            if(request.Action=="alternatives" && !projectMembers.Contains(handles.Lookup(request.AssetId,request.Revision)))
                throw new ReadFailure("not_available");
        }
        if (request.Action=="picture")
            criteria=criteria with {ReferenceImage=referenceImage??throw new ReadFailure("not_available")};
        if (request.Action=="alternatives")
        {
            var seed=handles.Lookup(request.AssetId,request.Revision);
            var (_,pack)=await snapshot.ResolveAsync(seed,stamp,ct);
            if (pack==null || !criteria.Packs.Contains(pack.Key) || !snapshot.CanUseInputs(seed,stamp,ct))
                throw new ReadFailure("not_available");
            criteria=criteria with {SimilarTo=seed};
        }
        if (criteria.Mode != "name" && index.Index == null) throw new ReadFailure("model_unavailable");
        int offset = cursor?.Offset ?? 0;
        var page = cursor?.List is {} list ? await search.PageAsync(list, offset, ct) : await search.OpenAsync(criteria, ct);
        if (criteria.Mode != "name" && (page.Coverage is "Fallback" or "NameOnly" || page.Index == null))
            throw new ReadFailure("model_unavailable");
        var original=cursor?.Stamp ?? stamp;
        if (page.Instance != stamp.InstanceId || page.Scope != stamp.ScopeEpoch || page.Catalog != original.CatalogRev ||
            stamp!=original && (criteria.Mode!="name" || !page.RefreshAvailable) ||
            page.Offset != offset || cursor != null && (page.List != cursor.List || page.Total != cursor.Total) ||
            criteria.Mode != "name" && (page.Index != index.Index || page.Mode is not ("Fast" or "Deep") ||
                page.Mode=="Deep" && criteria.Mode!="deep") ||
            page.Total < offset + page.Items.Length || page.Items.Length == 0 && offset < page.Total)
            throw new ReadFailure("stale_snapshot");
        if(request.Action=="facets")
        {
            var attributes=page.Facets??throw new ReadFailure("not_available");
            static object Axis(FilterRange axis)=>new {unit="mm",minimum=axis.Min,maximum=axis.Max,unknown=axis.Unknown};
            return Data(new {matched=page.Total,unknown=page.Unknown,width=Axis(attributes.Width),height=Axis(attributes.Height),
                depth=Axis(attributes.Depth),colors=attributes.Colors,unknown_color=attributes.UnknownColor,
                formats=attributes.Formats,unknown_format=attributes.UnknownFormat});
        }
        var matches = new List<object>();
        var review = new List<object>();
        int consumed = 0;
        foreach (var item in page.Items.Take(limit))
        {
            ct.ThrowIfCancellationRequested();
            if(projectMembers!=null && !projectMembers.Contains(new(stamp.LibraryId,item.AssetId,item.Revision)))
                throw new ReadFailure("stale_snapshot");
            var owner = await catalog.ContainingAsync(item.AssetId, ct);
            var pack = criteria.Packs.SingleOrDefault(p => p.PackId == owner && p.SourceId == item.SourceId);
            if (pack == default || item.HeightMm > criteria.MaxHeightMm ||
                criteria.Kind != null && criteria.Kind != item.Kind) throw new ReadFailure("not_available");
            if (criteria.MaxWidthMm!=null && (item.WidthMm==null || item.WidthMm>criteria.MaxWidthMm) ||
                criteria.MainColor!=null && criteria.MainColor!=item.MainColor || criteria.FileFormat!=null &&
                criteria.FileFormat!=item.FileFormat) throw new ReadFailure("stale_snapshot");
            var key = handles.Expose(new(stamp.LibraryId, item.AssetId, item.Revision));
            var unknown = new List<string>();
            if (item.HeightMm == null && criteria.MaxHeightMm != null) unknown.Add("height_mm");
            if (criteria.Without != null) unknown.Add("without");
            var row = new
            {
                asset_id = key.Id, revision = key.Revision, pack_id = handles.Pack(pack),
                name = Label(item.Name), kind = item.Kind, form = item.Form,
                offline_checked_utc_ms=item.OfflineCheckedUtc,height_mm=item.HeightMm,width_mm=item.WidthMm,
                main_color=item.MainColor,format=item.FileFormat,unverified=unknown,
                view_id = criteria.Mode=="name" ? null :
                    ViewHandle(new(stamp.LibraryId,item.AssetId,item.Revision),item.MatchReasons,stamp,index),
                match_group = criteria.Mode!="name" ? item.MatchReasons?.FirstOrDefault() ?? "review" : "literal",
                matched_by = criteria.Mode!="name" ? new[]{"inferred"}.Concat(item.MatchReasons ?? []).ToArray() : item.MatchReasons ?? []
            };
            (unknown.Count == 0 ? matches : review).Add(row);
            consumed++;
        }
        var warnings = new List<string>();
        if (criteria.Mode != "name" && (index.Partial || page.Coverage == "Partial")) warnings.Add("index_incomplete");
        if (criteria.Mode=="deep" && page.Mode!="Deep") warnings.Add("deep_not_completed");
        if (page.RefreshAvailable) warnings.Add("refresh_available");
        if (page.Unknown > 0) warnings.Add("unknown_values_excluded");
        if (page.Coverage is "Insufficient" or "Rejected") warnings.Add("insufficient_evidence");
        return Data(new
        {
            mode_used = criteria.Mode=="deep" && page.Mode!="Deep" ? "fast" : criteria.Mode, matches, needs_review = review, warnings,
            next_cursor = handles.Next(filter, original, index, page.List, offset + consumed, page.Total)
        });
    }
}
