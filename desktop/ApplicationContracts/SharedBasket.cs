using SceneTrove.Kernel;

namespace SceneTrove.ApplicationContracts;

// The desktop can combine the active library with closed, explicitly granted sources.
public sealed record BasketEntry(AssetReference Asset,string Library,string Name,string Kind,int? HeightMm,bool Offline,
    string Pack,string Format);
public sealed record SavedSelection(string Id,string Title,BasketEntry[] Members);
public sealed record BasketView(string Snapshot,string Owner,BasketEntry[] Items,SavedSelection[] Collections,
    string[] Disconnected);
public sealed record BasketCommand(string Snapshot,string Action,AssetReference[] Members,string? Title=null);
public sealed record BasketResultView(string Operation,string Action,int Changed);

public interface ISharedBasket
{
    Task<BasketView> BasketAsync(string[] grants,CancellationToken ct);
    Task<BasketResultView> ApplyBasketAsync(string[] grants,BasketCommand command,string operation,CancellationToken ct);
}
