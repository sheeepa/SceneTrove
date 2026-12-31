using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;
using static SceneTrove.Studio.Language;

namespace SceneTrove.Studio;

internal sealed partial class ExchangeSearchWindow
{
    sealed class GrantedScope(LibraryGrant grant)
    {
        public LibraryGrant Grant { get; } = grant;
        public bool Selected { get; set; } = true;
    }
    readonly List<GrantedScope> libraries = [];
    string? pendingOffer;

    static string ShortId(string id) => id[..Math.Min(8,id.Length)];

    void Remember(LibraryGrant grant)
    {
        foreach (var old in libraries.Where(x => x.Grant.LibraryId == grant.LibraryId).ToArray())
        {
            libraries.Remove(old);
            if (old.Grant.Id != grant.Id) service.Revoke(old.Grant.Id);
        }
        libraries.Add(new(grant));
    }

    void BuildScopes()
    {
        scopeList.Children.Clear();
        for (int i = 0; i < libraries.Count; i++)
        {
            var item = libraries[i];
            var grant = item.Grant;
            var box = new CheckBox
            {
                Name = "CrossScope" + i, Content = Line(grant.DisplayName, 13), IsChecked = item.Selected,
                HorizontalContentAlignment = HorizontalAlignment.Stretch, HorizontalAlignment = HorizontalAlignment.Stretch
            };
            AutomationProperties.SetName(box,grant.DisplayName);
            box.IsCheckedChanged += (_, _) => { item.Selected = box.IsChecked == true; Changed(); };
            var revoke = Action("CrossRevoke" + i, Say("撤销", "Revoke"), "flat");
            revoke.Padding = new Thickness(6, 4);
            AutomationProperties.SetName(revoke,Say("撤销 ", "Revoke ") + grant.DisplayName);
            revoke.Click += (_, _) =>
            {
                if (!libraries.Remove(item)) return;
                ClearSearchState();
                service.Revoke(grant.Id);
                BuildScopes();
                Changed();
            };
            var count = Say($"{grant.Packs} 个包", $"{grant.Packs} packs");
            var detail = Line($"{count}    ·    {ShortId(grant.LibraryId)}", 12, Muted);
            detail.Margin = new Thickness(25,0,0,4);
            scopeList.Children.Add(Sections("Auto,Auto",Row("*,Auto",box,revoke),detail));
        }
    }

    async Task AddLibraryAsync()
    {
        if (selecting || IsSearching || closed || libraries.Count >= 8) return;
        selecting = true;
        ClearSearchState();
        RefreshControls();
        var ct = lifetime.Token;
        try
        {
            var folder = await Dialogs.FolderAsync(this, Say("选择已关闭的 LibraryData", "Choose a closed LibraryData folder"));
            if (folder == null || closed) return;
            status.Text = Say("正在读取可用的资产包…", "Reading available packs…");
            var offer = await service.InspectAsync(folder, ct);
            pendingOffer = offer.Ticket;
            ct.ThrowIfCancellationRequested();
            if (offer.Packs.Length == 0)
            {
                Warn(Say("此资料库没有可授权的资产包。", "This library has no available packs."));
                return;
            }
            var choices = offer.Packs.Select(pack => (pack.Id, Box: new CheckBox
            {
                Content = Dialogs.Text(pack.Name + "    ·    " + pack.Source),
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                HorizontalAlignment = HorizontalAlignment.Stretch
            })).ToArray();
            var counter = Dialogs.Text("",true);
            int Count() => choices.Count(p => p.Box.IsChecked == true);
            void RefreshCount()
            {
                int n = Count();
                counter.Text = Say($"已选 {n} 个包。请选择 1 至 128 个。", $"{n} selected. Choose 1 to 128 packs.");
                counter.Foreground = n > 128 ? Warning : Muted;
            }
            bool changing = false;
            void SelectAll(bool value)
            {
                changing = true;
                foreach (var row in choices) row.Box.IsChecked = value;
                changing = false;
                RefreshCount();
            }
            foreach (var row in choices) row.Box.IsCheckedChanged += (_,_) => { if (!changing) RefreshCount(); };
            RefreshCount();
            var all = Dialogs.Button(Say("选择全部包", "Select all packs"),()=>SelectAll(true));
            all.IsEnabled = choices.Length <= 128;
            var clear = Dialogs.Button(Say("清空选择", "Clear selection"),()=>SelectAll(false));
            var body = Dialogs.Stack(Dialogs.Text(offer.DisplayName + "    ·    " + ShortId(offer.LibraryId)),
                Dialogs.Text(Say("只允许读取已勾选的包。再次授权同一库将替换之前的范围。关闭查找窗口即撤销。",
                    "Only checked packs can be read. Approving this library again replaces its scope. Access ends when you close search."),true),
                Dialogs.Line(all,clear),counter);
            foreach (var row in choices) body.Children.Add(row.Box);
            if (!await Dialogs.ShowAsync(this, Say("核对检索范围", "Choose search scope"),body,
                Say("允许本次查找", "Allow this search"), 690, 580, () => Count() is >= 1 and <= 128)) return;
            ct.ThrowIfCancellationRequested();
            var ids = choices.Where(row => row.Box.IsChecked == true).Select(row => row.Id).ToArray();
            var granted = await service.ApproveAsync(offer.Ticket,ids,ct);
            pendingOffer = null;
            if (closed) { service.Revoke(granted.Id); return; }
            Remember(granted);
            BuildScopes();
            query.Focus();
        }
        catch (OperationCanceledException) when (closed) { }
        catch (Exception ex)
        {
            if (!closed) Warn(ExchangeDialogs.Problem(ex is ReadFailure error ? error.Code : "invalid_path"));
        }
        finally
        {
            if (pendingOffer != null) service.Revoke(pendingOffer);
            pendingOffer = null;
            selecting = false;
            if (!closed)
            {
                status.Text = InitialMessage();
                RefreshControls();
            }
        }
    }

    internal void SetReference(byte[] bytes, string displayName)
    {
        if (closed) throw new ObjectDisposedException(nameof(ExchangeSearchWindow));
        if (bytes.Length is 0 or > ImageLimit || !ImageExtension(displayName)) throw new ReadFailure("invalid_reference");
        byte[] copy = bytes.ToArray();
        if (image != null) Array.Clear(image);
        image = copy;
        filename.Text = Say("参考图   ", "Reference   ") + Path.GetFileName(displayName);
        ToolTip.SetTip(filename,filename.Text);
        if (mode.SelectedIndex == 0) mode.SelectedIndex = 1;
        Changed();
    }

    static bool ImageExtension(string name) => Path.GetExtension(name).ToLowerInvariant() is ".png" or ".jpg" or ".jpeg";

    void ClearReference()
    {
        if (image != null) Array.Clear(image);
        image = null;
        filename.Text = "";
        ToolTip.SetTip(filename,null);
        Changed();
    }

    async Task PickPictureAsync()
    {
        if (closed || selecting || IsSearching) return;
        selecting = true;
        RefreshControls();
        byte[]? buffer = null;
        try
        {
            var picked = await StorageProvider.OpenFilePickerAsync(new()
            {
                Title = Say("选择本机参考图", "Choose a local reference image"),
                AllowMultiple = false,
                FileTypeFilter = [new FilePickerFileType("PNG / JPEG") { Patterns = ["*.png","*.jpg","*.jpeg"] }]
            });
            if (picked.Count == 0) return;
            using var file = picked.Single();
            if (closed) return;
            if (!ImageExtension(file.Name) || file.TryGetLocalPath() == null)
                throw new ReadFailure("invalid_reference");
            var ct = lifetime.Token;
            await using var input = await file.OpenReadAsync();
            if (!input.CanSeek || input.Length is <= 0 or > ImageLimit) throw new ReadFailure("invalid_reference");
            buffer = new byte[(int)input.Length];
            await input.ReadExactlyAsync(buffer,ct);
            ct.ThrowIfCancellationRequested();
            if (input.Length != buffer.Length) throw new ReadFailure("invalid_reference");
            // The shared library session validates dimensions, orientation and encoded pixels.
            SetReference(buffer,file.Name);
        }
        catch (OperationCanceledException) when (closed) { }
        catch (Exception)
        {
            if (!closed) Warn(Problem("invalid_reference"));
        }
        finally
        {
            if (buffer != null) Array.Clear(buffer);
            selecting = false;
            if (!closed) RefreshControls();
        }
    }

    void EndSession()
    {
        if (closed) return;
        closed = true;
        ClearSearchState();
        lifetime.Cancel();
        if (pendingOffer != null) service.Revoke(pendingOffer);
        pendingOffer = null;
        foreach (var item in libraries) service.Revoke(item.Grant.Id);
        libraries.Clear();
        scopeList.Children.Clear();
        if (image != null) Array.Clear(image);
        image = null;
        lifetime.Dispose();
    }
}
