using SceneTrove.Kernel;
namespace SceneTrove.Modules.Selection.Contracts;

public sealed record SelectionEntry(string Id, AssetReference? Asset, bool Chosen, string Note);
public sealed record SceneRecord(string Id, string Name, string Note, long Revision, SelectionEntry[] Choices, bool File = false,
    [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    bool Collection=false);
public sealed record SelectionRecord(long BasketVersion, long FavoriteVersion, AssetReference[] Basket,
    AssetReference[] Favorites, SceneRecord[] Scenes)
{
    public static SelectionRecord Empty => new(0, 0, [], [], []);
}
public sealed record SelectionReceipt(long Revision, long Sequence, string[] Approved);
public interface ISelectionStore
{
    SelectionRecord Get();
    SelectionReceipt? Find(string operation, string? digest);
    SelectionReceipt Save(CatalogStamp stamp, SelectionRecord expected, SelectionRecord next,
        long revision, string[] accepted, string operation, string digest);
}
