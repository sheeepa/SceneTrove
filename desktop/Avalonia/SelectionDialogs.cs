using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using SceneTrove.Contracts;
using SceneTrove.Presentation;
using SceneTrove.Presentation.Shell;
using static SceneTrove.Studio.Dialogs;
using static SceneTrove.Studio.Language;

namespace SceneTrove.Studio;

internal sealed class SelectionDialogs(Window owner, StudioShell model, Pictures pictures)
{
    public async Task CompareAsync()
    {
        var list = await model.Selection.CompareAsync();
        var area = new WrapPanel();
        foreach (var item in list)
        {
            var tile = item.Card;
            var image = new Artwork { Provider = pictures, Subject = tile.Asset, Height = 177, Background = Brush.Parse("#141416") };
            var title = Text(tile.Asset.Name);
            title.FontSize = 16;
            title.FontWeight = FontWeight.SemiBold;
            var panel = Stack(image, title, Text(tile.Origin, true), Text(tile.Type + "   ·   " + tile.Role),
                Text("X × Y × Z\n" + item.Dimensions), Text(Say("三角面数  ", "Triangles  ") + item.Triangles),
                Text(Say("材质槽  ", "Material slots  ") + item.Slots), Text(tile.Asset.ObjectKey, true));
            panel.Margin = new Thickness(6);
            panel.Width = 232;
            area.Children.Add(panel);
        }
        await ShowAsync(owner, model.L.Compare, area, width: 72 + 244 * list.Length, height: 635);
    }

    public async Task NotesAsync()
    {
        string[] selected = model.Selection.Current();
        var prepared = await model.Desk.PrepareNotesAsync(selected);
        var note = new TextBox { Text = selected.Length == 1 ? prepared.Rows[0].Note : "",
            AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 105, MaxLength = 512 };
        var form = new ComboBox { ItemsSource = new[] { Say("保留原组成", "Keep existing classification"),
            Say("整件", "Whole"), Say("部件", "Part"), Say("成组", "Group"), Say("未知", "Unknown") }, SelectedIndex = 0 };
        var explain = Text(Say($"将更新 {selected.Length} 件物件。填写新备注会覆盖原备注。",
            $"Editing {selected.Length} items. New notes replace existing ones."),true);
        var keep = new CheckBox { Content = Say("保留原备注", "Keep existing notes"), IsChecked = selected.Length > 1 };
        if (!await ShowAsync(owner, model.L.Notes, Stack(explain, note, keep, form), model.L.Apply, 520, 418)) return;
        string? kind = form.SelectedIndex switch { 1 => "whole", 2 => "part", 3 => "group", 4 => "unknown", _ => null };
        await model.Desk.ChangeNotesAsync(prepared, note.Text, kind, keep.IsChecked == true);
    }

    public async Task EditAsync(Scene? original)
    {
        var draft = original ?? model.Desk.FromIds(model.Selection.Current());
        if (draft.Entries.Length == 0) return;
        var decisions = await model.Desk.DecisionsAsync(draft);
        var name = new TextBox { Text = draft.Title, MaxLength = 96 };
        var notes = new TextBox { Text = draft.Note, MaxLength = 512, PlaceholderText = model.L.Notes };
        var body = Stack(name, notes, Text(Say("勾选确定项，取消勾选可保留备选。", "Check confirmed items. Leave alternatives unchecked."), true));
        var rows = new List<(Choice Choice, CheckBox Chosen, TextBox Note)>();
        foreach (var entry in decisions)
        {
            var check = new CheckBox { Content = entry.Name, IsChecked = entry.Chosen, IsEnabled = entry.Tile != null };
            var note = new TextBox { Text = entry.Note, PlaceholderText = Say("选用理由", "Reason"), MaxLength = 512 };
            body.Children.Add(Stack(check, note));
            rows.Add((entry.Entry, check, note));
        }
        if (await ShowAsync(owner, model.L.Save, body, model.L.Save, height: 660, valid: () =>
            !string.IsNullOrWhiteSpace(name.Text) && rows.Any(r => r.Chosen.IsChecked == true)))
        {
            var entries = rows.Select(r => r.Choice with { Chosen = r.Chosen.IsChecked == true, Note = r.Note.Text ?? "" }).ToArray();
            var saved = await model.Selection.SaveAsync(name.Text!, notes.Text ?? "", entries, draft);
            model.Desk.Notify(Say($"已保存方案「{saved.Title}」", $"Saved “{saved.Title}”"));
        }
    }

    public async Task PlansAsync()
    {
        var plans = model.Desk.Desk?.Scenes ?? [];
        if (plans.Length == 0)
        {
            await AskAsync(owner, model.L.Plans, Say("在图库中选取物件，使用「保存方案」记录确定项和备选。",
                "Select assets in the gallery and save a plan to keep confirmed choices and alternatives."));
            return;
        }
        var list = new ListBox { ItemsSource = plans.Select(s => $"{s.Title}   ·   {s.Entries.Count(c => c.Chosen)} / {s.Entries.Length}").ToList(),
            SelectedIndex = 0, MaxHeight = 315 };
        var edit = new CheckBox { Content = Say("编辑确定项、备选和备注", "Edit choices, alternatives and notes") };
        if (!await ShowAsync(owner, model.L.Plans, Stack(list,edit), model.L.Open, height: 525) || list.SelectedIndex < 0) return;
        var selected = plans[list.SelectedIndex];
        if (edit.IsChecked == true) await EditAsync(selected);
        else await model.NavigateAsync("scenes", scene: selected);
    }
}
