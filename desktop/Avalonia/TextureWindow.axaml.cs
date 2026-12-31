using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;
namespace SceneTrove.Studio;

public sealed partial class TextureWindow : Window
{
    readonly ITextureAccess? access;
    readonly AssetReference? initial;
    readonly string? initialTitle;
    readonly bool english = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "en";
    readonly DispatcherTimer review = new() { Interval = TimeSpan.FromSeconds(3) };
    readonly List<TextureChannel> bands = [];
    ITextureDocument? document;
    TextureFrame? current;
    Avalonia.Media.Imaging.Bitmap? bitmap;
    CancellationTokenSource? loading;
    CancellationTokenSource? drawing;
    bool updating = true, finished, checking;
    bool sphere;
    int tiles = 1;
    string T(string zh, string en) => english ? en : zh;

    public TextureWindow(ITextureAccess access, AssetReference asset, string? title = null) : this()
    {
        this.access = access;
        initial = asset;
        initialTitle = title;
    }

    // The AXAML loader can create a view without a library. Such a view has no access token.
    public TextureWindow()
    {
        InitializeComponent();
        Title = Heading.Text = T("贴图检查", "Texture inspector");
        Finish.Content = T("关闭", "Close");
        Reset.Content = T("复位", "Reset");
        Flat.Content = T("平面", "Flat");
        Orb.Content = T("材质球", "Sphere");
        ChannelLabel.Text = T("查看通道", "Channel");
        TileLabel.Text = T("平铺次数", "Tiling");
        SpaceLabel.Text = T("颜色解读", "Color interpretation");
        GreenDown.Content = T("反转绿色通道（−Y）", "Flip green (−Y)");
        SourceLabel.Text = T("原始贴图", "Source texture");
        Spaces.ItemsSource = new[] { T("跟随文件", "From file"), "sRGB", T("线性", "Linear") };
        Usage.Text = T("数字键 1–4 切换平铺，R G B A 查看分量。这里只预览，不改动文件。",
            "Use 1–4 to tile and R G B A to inspect channels. Preview only. The file stays unchanged.");
        Opened += async (_, _) =>
        {
            if (initial == null) { Error(new ReadFailure("not_available")); return; }
            review.Start();
            if (loading == null && document == null) await LoadAsync(initial.Value, initialTitle);
        };
        review.Tick += Verify;
        Closed += (_, _) =>
        {
            finished = true;
            review.Stop();
            ClearDocument();
        };
    }

    string Label(TextureChannel channel) => channel switch
    {
        TextureChannel.Color => T("原色与透明度", "Color + alpha"),
        TextureChannel.Rgb => "RGB",
        TextureChannel.Red => T("红色 · R", "Red · R"),
        TextureChannel.Green => T("绿色 · G", "Green · G"),
        TextureChannel.Blue => T("蓝色 · B", "Blue · B"),
        TextureChannel.Alpha => T("透明度 · A", "Alpha · A"),
        TextureChannel.Normal => T("切线法线", "Tangent normal"),
        TextureChannel.Orm => T("ORM 组合", "ORM composite"),
        TextureChannel.Occlusion => T("环境遮蔽 · R", "Occlusion · R"),
        TextureChannel.Roughness => T("粗糙度 · G", "Roughness · G"),
        TextureChannel.Metallic => T("金属度 · B", "Metallic · B"),
        _ => ""
    };

    void ClearImage()
    {
        Artwork.Source = null;
        bitmap?.Dispose();
        bitmap = null;
        current = null;
        Pixel.Text = PreviewSize.Text = "";
    }

    void ClearDocument()
    {
        var priorLoad = loading;
        var priorDraw = drawing;
        loading = drawing = null;
        var old = document;
        document = null;
        priorLoad?.Cancel();
        priorDraw?.Cancel();
        old?.Dispose();
        SettingsPanel.IsEnabled = Reset.IsEnabled = false;
        ImageFacts.Text = SpaceFacts.Text = "";
        ClearImage();
    }

    void ShowNotice(string message)
    {
        Message.Text = message;
        MessagePanel.IsVisible = message.Length > 0;
    }

    void Error(Exception error)
    {
        ClearDocument();
        ShowNotice(error switch
        {
            ReadFailure { Code: "budget" or "texture_budget" } =>
                T("文件太大，无法在当前预览预算内解码。", "The file exceeds the preview budget."),
            ReadFailure { Code: "unsupported_texture" or "unsupportedFormat" } =>
                T("此格式或编码暂不支持通道检查。", "Channel inspection is unavailable for this format or encoding."),
            ReadFailure { Code: "not_available" or "source_changed" or "stale_snapshot" } =>
                T("来源或修订发生变化，请重新选择物件。", "The source or revision changed. Select the item again."),
            _ => T("无法读取贴图。请检查文件是否完整、来源是否在线。", "Check the image and make sure its source is online.")
        });
    }

    public async Task LoadAsync(AssetReference asset, string? title = null)
    {
        if (finished) return;
        if (access == null) { Error(new ReadFailure("not_available")); return; }
        ClearDocument();
        AssetName.Text = title ?? "";
        ToolTip.SetTip(AssetName, AssetName.Text);
        ShowNotice(T("正在读取原始像素…", "Reading source pixels…"));
        using var work = new CancellationTokenSource();
        loading = work;
        try
        {
            var opened = await access.OpenAsync(asset, work.Token);
            if (finished || work != loading) { opened.Dispose(); return; }
            document = opened;
            var info = opened.Info;
            if (info.Asset != asset) throw new ReadFailure("stale_snapshot");
            updating = true;
            bands.Clear();
            bands.AddRange(Enum.GetValues<TextureChannel>().Where(c => c != TextureChannel.Alpha || info.Alpha));
            Channels.ItemsSource = bands.Select(Label).ToArray();
            Alpha.IsEnabled = info.Alpha;
            string format = info.Format == "HDR" ? "HDR · RGBE" : info.Format;
            ImageFacts.Text = $"{format}    ·    {info.Width} × {info.Height} px\n" +
                $"{info.Depth} bit    ·    " + (info.Alpha ? "RGBA" : T("无 Alpha", "No alpha"));
            string space = info.DeclaredSpace switch
            {
                "sRGB" => "sRGB", "linear" => T("线性", "Linear"),
                "profile" => T("嵌入色彩配置", "Embedded profile"), _ => T("未标明", "Unspecified")
            };
            SpaceFacts.Text = T("文件色彩空间   ", "File color space   ") + space;
            SettingsPanel.IsEnabled = Reset.IsEnabled = true;
            Defaults();
            await DrawAsync();
        }
        catch (Exception ex) when (work == loading && !finished) { Error(ex); }
        catch (Exception) when (work != loading || finished) { }
        finally { if (loading == work) loading = null; }
    }

    async void Verify(object? sender, EventArgs args)
    {
        if (checking || finished || document is not { } shown) return;
        checking = true;
        try { await shown.ValidateAsync(default); }
        catch (Exception e) { if (document == shown && !finished) Error(e); }
        finally { checking = false; }
    }

    void Defaults()
    {
        updating = true;
        sphere = false;
        tiles = 1;
        Channels.SelectedIndex = Spaces.SelectedIndex = 0;
        GreenDown.IsChecked = false;
        Exposure.Value = 0;
        updating = false;
    }

    TextureSettings CurrentSettings()
    {
        var channel = bands[Channels.SelectedIndex];
        return new(channel, sphere, tiles, (TextureSpace)Spaces.SelectedIndex,
            GreenDown.IsChecked == true, sphere ? 800 : 1280, (int)Exposure.Value);
    }

    void Sync(TextureSettings settings, TextureInfo info)
    {
        Flat.Classes.Set("active", !sphere);
        Orb.Classes.Set("active", sphere);
        foreach (var control in new[] { Tile1, Tile2, Tile3, Tile4 })
            control.Classes.Set("active", control.Tag as string == tiles.ToString(CultureInfo.InvariantCulture));
        foreach (var control in new[] { Red, Green, Blue, Alpha })
            control.Classes.Set("active", control.Tag as string == settings.Channel.ToString());
        bool color = settings.Channel is TextureChannel.Color or TextureChannel.Rgb;
        GreenDown.IsVisible = settings.Channel == TextureChannel.Normal;
        ExposureControls.IsVisible = info.FloatingPoint && color;
        ExposureLabel.Text = T("曝光补偿", "Exposure") + $"    {settings.Exposure:+0;-0;0} EV";
        Spaces.IsEnabled = color;
        BandHelp.Text = settings.Channel switch
        {
            TextureChannel.Normal => T("按切线空间解读 XYZ。默认 +Y 向上。", "Tangent XYZ, +Y up by default."),
            TextureChannel.Orm or TextureChannel.Occlusion or TextureChannel.Roughness or TextureChannel.Metallic =>
                T("ORM 预设按 R 遮蔽、G 粗糙度、B 金属度读取。请核对实际用途。",
                    "ORM preset uses R for occlusion, G for roughness and B for metallic. Confirm the actual layout."),
            _ => sphere
                ? T("用固定灯光观察曲面上的颜色和细节。", "Inspect the surface under fixed studio lighting.")
                : T("观察拼接边缘，检查接缝和透明区域。", "Inspect the edges for seams and transparent areas.")
        };
        SpaceHelp.Text = !color
            ? T("按数据读取，不做伽马转换。", "Data channels bypass gamma conversion.")
            : settings.Space == TextureSpace.Auto && info.DeclaredSpace is not ("sRGB" or "linear")
                ? T("按 sRGB 预览，未校准嵌入配置。", "Preview assumes sRGB. Embedded profiles are not calibrated.")
                : info.FloatingPoint
                    ? T("预览已做色调映射。下方读数保留浮点范围。", "Tone-mapped preview. Readouts keep floating-point values.")
                    : T("只调整显示，通道读数不变。", "Only the display changes. Channel values stay unchanged.");
    }

    async Task DrawAsync()
    {
        if (finished || updating || document is not { } shown || Channels.SelectedIndex < 0 || Spaces.SelectedIndex < 0) return;
        var priorDraw = drawing;
        using var work = new CancellationTokenSource();
        drawing = work;
        priorDraw?.Cancel();
        var settings = CurrentSettings();
        Sync(settings, shown.Info);
        ShowNotice(T("正在生成预览…", "Rendering…"));
        try
        {
            var result = await shown.RenderAsync(settings, work.Token);
            if (work != drawing || finished || document != shown) return;
            if (result.Info != shown.Info || result.Settings != settings) throw new ReadFailure("stale_snapshot");
            using var stream = new MemoryStream(result.Png, false);
            var next = new Avalonia.Media.Imaging.Bitmap(stream);
            var prior = bitmap;
            bitmap = next;
            Artwork.Source = next;
            prior?.Dispose();
            current = result;
            PreviewSize.Text = T("显示", "Preview") + $"  {result.Width} × {result.Height}";
            Pixel.Text = T("移到贴图上查看原始 RGBA 值", "Hover to sample source RGBA values");
            ShowNotice("");
        }
        catch (Exception ex) { if (!finished && work == drawing && document == shown) Error(ex); }
        finally { if (drawing == work) drawing = null; }
    }

    void InspectPixel(object? sender, PointerEventArgs args)
    {
        if (document == null || current == null || drawing != null) return;
        var point = args.GetPosition(Artwork);
        var size = Artwork.Bounds.Size;
        double scale = Math.Min(size.Width / current.Width, size.Height / current.Height);
        if (!(scale > 0)) return;
        double u = .5 + (point.X - size.Width * .5) / (current.Width * scale);
        double v = .5 + (point.Y - size.Height * .5) / (current.Height * scale);
        try
        {
            if (document.Sample(current, u, v) is not { } p) { LeavePixel(sender, args); return; }
            Pixel.Text = FormattableString.Invariant($"({p.X}, {p.Y})    R {p.R:G5}    G {p.G:G5}    B {p.B:G5}    A {p.A?.ToString("G5", CultureInfo.InvariantCulture) ?? "—"}");
        }
        catch (Exception ex) { Error(ex); }
    }
    void LeavePixel(object? sender, PointerEventArgs args) =>
        Pixel.Text = T("移到贴图上查看原始 RGBA 值", "Hover to sample source RGBA values");

    async void Shortcut(object? sender, KeyEventArgs args)
    {
        if (args.KeyModifiers != KeyModifiers.None || Channels.IsDropDownOpen || Spaces.IsDropDownOpen) return;
        if (args.Key == Key.Escape) { args.Handled = true; Close(); return; }
        if (document == null || updating) return;
        int selected = args.Key switch
        {
            Key.R => bands.IndexOf(TextureChannel.Red), Key.G => bands.IndexOf(TextureChannel.Green),
            Key.B => bands.IndexOf(TextureChannel.Blue), Key.A => bands.IndexOf(TextureChannel.Alpha),
            Key.N => bands.IndexOf(TextureChannel.Normal), Key.O => bands.IndexOf(TextureChannel.Orm),
            Key.C => bands.IndexOf(TextureChannel.Color), _ => -1
        };
        if (selected >= 0) { args.Handled = true; Channels.SelectedIndex = selected; return; }
        if (args.Key is >= Key.D1 and <= Key.D4)
        {
            args.Handled = true;
            tiles = (int)args.Key - (int)Key.D0;
            await DrawAsync();
        }
    }

    void CloseClick(object? sender, RoutedEventArgs args) => Close();
    async void ResetClick(object? sender, RoutedEventArgs args) { Defaults(); await DrawAsync(); }
    async void Projection(object? sender, RoutedEventArgs args) { sphere = sender == Orb; await DrawAsync(); }
    async void Repeat(object? sender, RoutedEventArgs args)
    {
        if (sender is Button { Tag:string value } && int.TryParse(value, out int count))
        { tiles = count; await DrawAsync(); }
    }
    void Band(object? sender, RoutedEventArgs args)
    {
        if (sender is Button { Tag:string value } && Enum.TryParse<TextureChannel>(value, out var channel))
            Channels.SelectedIndex = bands.IndexOf(channel);
    }
    async void ChoiceChanged(object? sender, SelectionChangedEventArgs args) => await DrawAsync();
    async void ExposureChanged(object? sender, RangeBaseValueChangedEventArgs args) => await DrawAsync();
    async void OptionsChanged(object? sender, RoutedEventArgs args) => await DrawAsync();
}
