using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using SceneTrove.Presentation;
using SceneTrove.Presentation.Gallery;

namespace SceneTrove.Studio;

public sealed partial class Strip : UserControl
{
    public Strip()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Load();
        AttachedToVisualTree += (_, _) => Load();
    }

    StudioWindow? Owner => TopLevel.GetTopLevel(this) as StudioWindow;
    void Load()
    {
        if (Owner is {} owner && DataContext is GalleryRow row)
            owner.LoadRow(row);
    }

    void SelectTile(object? sender, PointerPressedEventArgs args)
    {
        if (sender is not Control { DataContext: Tile tile } control || Owner is not {} owner)return;
        if(args.GetCurrentPoint(this).Properties.IsRightButtonPressed)
        {
            owner.EditorTileMenu(control,tile);
            return;
        }
        if(!args.GetCurrentPoint(this).Properties.IsLeftButtonPressed)return;
        owner.TilePressed(tile, args.KeyModifiers);
    }

    void OpenTile(object? sender, TappedEventArgs args)
    {
        if (sender is Control { DataContext: Tile tile } && Owner is {} owner)
            owner.TileOpened(tile);
    }

    void PackPressed(object? sender, PointerPressedEventArgs args)
    {
        if (sender is not Control { DataContext: CoverTile tile } || Owner is not {} owner ||
            !args.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        owner.PackPressed(tile);
    }
}
