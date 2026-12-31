using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using SceneTrove.Presentation;
using static SceneTrove.Studio.Language;

namespace SceneTrove.Studio;

internal static class Dialogs
{
    public static async Task<string?> FolderAsync(Window owner, string title)
    {
        var picked = await owner.StorageProvider.OpenFolderPickerAsync(new() { Title = title, AllowMultiple = false });
        if (picked.Count == 0) return null;
        using var folder = picked.Single();
        return folder.TryGetLocalPath() ?? throw new IOException();
    }

    public static async Task<string?> FileAsync(Window owner, string title, params string[] patterns)
    {
        var picked = await owner.StorageProvider.OpenFilePickerAsync(new()
        {
            Title = title, AllowMultiple = false, FileTypeFilter = [new FilePickerFileType(title) { Patterns = patterns }]
        });
        if (picked.Count == 0) return null;
        using var file = picked.Single();
        return file.TryGetLocalPath() ?? throw new IOException();
    }

    public static Button Button(string label, Action? click = null, bool primary = false)
    {
        var button = new Button { Content = label };
        if (primary) button.Classes.Add("primary");
        if (click != null) button.Click += (_, _) => click();
        return button;
    }

    public static TextBlock Text(string text, bool muted = false)
    {
        var label = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, LineHeight = 21 };
        if (muted) label.Foreground = Brush.Parse("#AFAFB3");
        return label;
    }

    public static StackPanel Stack(params Control[] items)
    {
        var result = new StackPanel { Spacing = 12 };
        foreach (var item in items) result.Children.Add(item);
        return result;
    }

    public static StackPanel Line(params Control[] items)
    {
        var result = Stack(items);
        result.Orientation = Orientation.Horizontal;
        result.Spacing = 8;
        return result;
    }

    public static async Task<bool> AskAsync(Window owner, string title, string body, string? action = null) =>
        await ShowAsync(owner, title, Text(body), action, 525, 290);

    public static async Task<bool> ShowAsync(Window owner, string title, Control body, string? action = null,
        double width = 600, double height = 540, Func<bool>? valid = null)
    {
        var window = new Window
        {
            Title = title, Width = Math.Min(width, Math.Max(450, owner.Bounds.Width - 42)),
            Height = Math.Min(height, Math.Max(300, owner.Bounds.Height - 44)),
            MinWidth = 390, MinHeight = 245, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ShowInTaskbar = false
        };
        var panel = new DockPanel { Margin = new Thickness(22, 19) };
        var headline = new TextBlock { Text = title, FontSize = 19, FontWeight = FontWeight.SemiBold,
            TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 0, 16) };
        DockPanel.SetDock(headline, Dock.Top);
        panel.Children.Add(headline);
        var dismiss = Button(action == null ? Say("关闭", "Close") : Say("取消", "Cancel"), () => window.Close(false));
        dismiss.IsCancel = true;
        var buttons = Line(dismiss);
        buttons.Margin = new Thickness(0, 16, 0, 0);
        buttons.HorizontalAlignment = HorizontalAlignment.Right;
        if (action != null)
            buttons.Children.Add(Button(action, () => { if (valid?.Invoke() != false) window.Close(true); }, true));
        DockPanel.SetDock(buttons, Dock.Bottom);
        panel.Children.Add(buttons);
        panel.Children.Add(new ScrollViewer { Content = body });
        window.Content = panel;
        return await window.ShowDialog<bool>(owner);
    }
}
