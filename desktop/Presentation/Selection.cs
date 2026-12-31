using CommunityToolkit.Mvvm.ComponentModel;
using SceneTrove.Contracts;

namespace SceneTrove.Presentation;

public sealed partial class Workspace
{
    [ObservableProperty] public partial Desk? Desk { get; private set; }
    [ObservableProperty] public partial bool Saving { get; private set; }
    public bool BasketReady=>ports?.Selection is not ISelectionUpdates {BasketReady:false};
    public string? PendingOperation=>activity.Pending?.Id;

    public async Task SyncDeskAsync()
    {
        if (!Online || (ports?.Selection ?? client as ISelection) is not ISelection selections) return;
        var generation = sessionEpoch;
        var value = await selections.ReadAsync(lifetime.Token);
        if (generation != sessionEpoch || !Online) return;
        AcceptDesk(value);
        if (Filter.Collection != null && !(Filter.Ids??[]).SequenceEqual(ResolveCollection(Filter).Ids??[]))
            await SearchAsync(Filter,false);
    }
    Search ResolveCollection(Search search) => search.Collection switch
    {
        "basket" => search with { Ids=Desk?.Basket??[] },
        "favorites" => search with { Ids=Desk?.Favorites??[] },
        _ => search
    };
    public void AcceptDesk(Desk value)
    {
        if (!Online || (Desk != null && ulong.Parse(value.EventSeq) < ulong.Parse(Desk.EventSeq))) return;
        if (Page != null && value.ScopeEpoch != Page.ScopeEpoch) return;
        Desk = value;
    }

    public async Task<Outcome> SaveAsync(Edit edit)
    {
        if(edit is Edit.Correction correction)
        {
            var prepared=await PrepareNotesAsync([correction.AssetId]);
            if(prepared.Snapshot.CorrectionRev!=correction.ExpectedRev)throw Mismatch();
            return await ChangeNotesAsync(prepared,correction.Note,correction.Form);
        }
        if(edit is Edit.Favorite favorite)
        {
            if(RequireDesk().FavoriteRev!=favorite.ExpectedRev)throw Mismatch();
            return await FavoriteAsync(favorite.AssetId,favorite.Selected);
        }
        return await SubmitAsync(edit,null);
    }

    public bool FileTransferAvailable=>CanImport && ProjectView && Detail?.Item is { } item &&
        item.Kind is "material" or "texture" or "skeleton" or "skeletalMesh" or "animation" or "other" &&
        Package is {Status:"matched",Mount:"matched" or "relative"} p && p.Revision==item.Rev &&
        p.Exported is "Texture2D" or "TextureCube" or "Material" or "MaterialInstanceConstant" or
            "MaterialFunction" or "MaterialParameterCollection" or "PhysicsAsset" or "Skeleton" or "SkeletalMesh" or "AnimSequence";
    public async Task<Scene> SaveProjectFileAsync()
    {
        if(!FileTransferAvailable || Detail?.Item is not { } file || PendingRefresh)
            throw new CoreError("Blocked",TextOf("工程文件的来源、类型或版本需重新核对。"));
        var key=Guid.NewGuid().ToString("N");
        var outcome=await SaveAsync(new Edit.FileDecision(key,Guid.NewGuid().ToString("N"),file.AssetId,file.Rev));
        var stored=Desk?.Scenes.SingleOrDefault(s=>s.SceneId==key);
        if(stored is not {ProjectFile:true,Entries.Length:1} || stored.Revision!=outcome.Revision ||
            stored.Entries[0].AssetId!=file.AssetId || !stored.Entries[0].Chosen ||
            !outcome.Approved.SequenceEqual([file.AssetId]))
            throw new CoreError("RevisionConflict",TextOf("文件已变化，未能确认本次独立交接清单。"));
        return stored;
    }
    public Task<Outcome> SceneAsync(Scene scene) =>
        SaveAsync(new Edit.Save(scene.Revision,scene.SceneId,scene.Title,scene.Note,scene.Entries,Desk?.ScopeEpoch,Desk?.CatalogRev));
}
