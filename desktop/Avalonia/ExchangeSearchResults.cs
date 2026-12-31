using System.Globalization;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;
using static SceneTrove.Studio.Language;

namespace SceneTrove.Studio;

internal sealed partial class ExchangeSearchWindow
{
    sealed record Boundary(string? Cursor, int Offset);
    readonly List<Boundary> pages = [];
    readonly List<Avalonia.Media.Imaging.Bitmap> images = [];
    Boundary? more;

    static string KindName(string? key) => key switch
    {
        null => Say("全部物件", "All assets"),
        "staticMesh" => Say("静态网格", "Static mesh"),
        "blueprint" => Say("组合蓝图", "Blueprint"),
        "model" => Say("三维模型", "3D model"),
        "image" => Say("独立图片", "Image"),
        _ => Say("待核实类型", "Unknown type")
    };

    static string Problem(string code) => code switch
    {
        "index_missing" => Say("有资料库尚未建立索引。请单独打开该库完成建库，或选择名称与目录查找。",
            "A library is missing its index. Open it separately to build the index, or choose Name & path."),
        "incompatible_model" => Say("各库的模型或索引版本不兼容。请使用相同的检索模型重建索引，或缩小范围。",
            "These libraries use incompatible models or indexes. Rebuild using the same search model, or narrow the scope."),
        "invalid_index" => Say("索引无法通过核验。请在对应资料库中重建索引。",
            "An index failed verification. Rebuild it in the owning library."),
        "model_unavailable" => Say("本机模型不可用。请核对当前库的离线组件与启用状态。",
            "The local model is unavailable. Check the offline components in the current library."),
        "invalid_reference" or "invalid_preview" or "preview_too_large" =>
            Say("请选择一张不超过 8 MiB 的本机 PNG 或 JPEG 图片。", "Choose a local PNG or JPEG up to 8 MiB."),
        "invalid_input" => Say("请核对检索条件和参考图。智能描述和排除文字各限 512 个 UTF-8 字节。",
            "Check the filters and reference image. Each search or exclusion description can use up to 512 UTF-8 bytes."),
        "empty_description" => Say("请输入物件描述，或选择一张参考图。", "Describe an asset or select a reference image."),
        "invalid_width" => Say("请输入毫米单位的正整数宽度。","Enter a positive width in millimetres."),
        "invalid_height" => Say("高度上限请填写正整数，单位为毫米。", "Enter a positive whole number of millimetres."),
        "name_conditions" => Say("参考图和排除描述需要智能或深度模式。请切换模式，或移除这些条件。",
            "Images and exclusion text require Smart or Deep. Switch modes or remove these conditions."),
        "stale_snapshot" or "not_available" or "source_changed" => Say("来源、索引或授权已变化。请重新查找，必要时重新添加资料库。",
            "A source, index or permission changed. Search again or add the library again."),
        "busy" => Say("资源正忙。请等待后台处理或编辑器空闲后重试。", "Resources are busy. Retry when the editor and background jobs are idle."),
        "over_budget" => Say("当前范围过大。请减少资料库或资产包再试。", "The search is too large. Select fewer libraries or packs."),
        _ => ExchangeDialogs.Problem(code)
    };

    bool HasScope => current.IsChecked == true || libraries.Any(row => row.Selected);

    string InitialMessage() => !HasScope
        ? Say("添加资料库并选择资产包，或勾选当前库。", "Add a library and choose packs, or include the current library.")
        : mode.SelectedIndex == 0
            ? Say("输入名称或相对目录。留空可浏览已选范围。", "Enter a name or relative path. Leave it blank to browse.")
            : Say("在所选库中搜索。每个库都需要兼容且有效的索引。",
                "Each selected library needs a compatible, up-to-date index.");

    void Warn(string? value)
    {
        warning.Text = value ?? "";
        warning.IsVisible = !string.IsNullOrEmpty(value);
    }

    void RefreshControls()
    {
        bool idle = !closed && !selecting && running == null;
        add.IsEnabled = idle && libraries.Count < 8;
        picture.IsEnabled = idle;
        find.IsEnabled = idle && HasScope;
        basketButton.IsEnabled=idle;
        stop.IsVisible = running != null;
        progress.IsVisible = running != null;
        previous.IsEnabled = idle && pages.Count > 1;
        next.IsEnabled = idle && more != null;
        pageNumber.IsVisible = pages.Count > 0;
        remove.IsVisible = filename.IsVisible = image != null;
    }

    void ClearRows()
    {
        VisibleHits = [];
        results.Children.Clear();
        foreach (var bitmap in images) bitmap.Dispose();
        images.Clear();
        viewport.Offset = default;
        more = null;
        pageNumber.Text = "";
        Warn(null);
    }

    void ClearSearchState()
    {
        var old = running;
        running = null;
        old?.Cancel();
        pages.Clear();
        ClearRows();
    }

    void Changed()
    {
        if (closed) return;
        ClearSearchState();
        bool semantic = mode.SelectedIndex > 0;
        query.PlaceholderText = !semantic ? Say("名称或相对目录", "Name or relative path") :
            image == null ? Say("用中文或英文描述物件", "Describe an asset in Chinese or English") :
                Say("补充描述，或留空仅按图片查找", "Add a description, or leave blank for image only");
        without.IsEnabled = semantic || !string.IsNullOrWhiteSpace(without.Text);
        without.PlaceholderText = semantic ? Say("排除描述（可选）", "Exclude a description (optional)") :
            Say("智能与深度模式可排除描述", "Exclusions are available in Smart and Deep");
        status.Text = InitialMessage();
        if (!semantic && (image != null || !string.IsNullOrWhiteSpace(without.Text))) Warn(Problem("name_conditions"));
        RefreshControls();
    }

    void CancelSearch()
    {
        ClearSearchState();
        status.Text = Say("已取消查找，条件已保留。", "Search cancelled. Your filters are unchanged.");
        RefreshControls();
    }

    LibraryQuery Request()
    {
        var text = query.Text?.Trim() ?? "";
        string? omit = string.IsNullOrWhiteSpace(without.Text) ? null : without.Text!.Trim();
        if (mode.SelectedIndex < 0 || kind.SelectedIndex < 0) throw new ReadFailure("invalid_input");
        string selected = Modes[mode.SelectedIndex];
        if (selected == "name" && (omit != null || image != null)) throw new ReadFailure("name_conditions");
        if (selected != "name" && text.Length == 0 && image == null) throw new ReadFailure("empty_description");
        if (selected != "name" && Encoding.UTF8.GetByteCount(text) > 512 ||
            omit != null && Encoding.UTF8.GetByteCount(omit) > 512) throw new ReadFailure("invalid_input");
        int? ceiling = null;
        if (!string.IsNullOrWhiteSpace(height.Text))
        {
            if (!int.TryParse(height.Text.Trim(),NumberStyles.None,CultureInfo.InvariantCulture,out int mm) || mm < 1)
                throw new ReadFailure("invalid_height");
            ceiling = mm;
        }
        int? width=null;
        if(!string.IsNullOrWhiteSpace(widthLimit.Text))
        {
            if(!int.TryParse(widthLimit.Text.Trim(),NumberStyles.None,CultureInfo.InvariantCulture,out int measured) || measured<1)
                throw new ReadFailure("invalid_width");
            width=measured;
        }
        string? format=string.IsNullOrWhiteSpace(fileFormat.Text)?null:fileFormat.Text.Trim();
        string? color=mainColor.SelectedIndex>0?StudioWindow.ColorFamilies[mainColor.SelectedIndex-1]:null;
        return new(text,selected,omit,image?.ToArray(),Kinds[kind.SelectedIndex],ceiling,noParts.IsChecked == true,
            Thumbnails:true,FoldCopies:copies.IsChecked!=true,MaxWidthMm:width,FileFormat:format,MainColor:color);
    }

    internal Task SearchAsync()
    {
        if (closed || selecting) return Task.CompletedTask;
        ClearSearchState();
        return RequestPageAsync(new(null,0), false);
    }

    Task TurnAsync(bool forward)
    {
        if (closed || selecting || IsSearching) return Task.CompletedTask;
        if (forward && more is { } following) return RequestPageAsync(following, false);
        return !forward && pages.Count > 1 ? RequestPageAsync(pages[^2], true) : Task.CompletedTask;
    }

    async Task RequestPageAsync(Boundary boundary, bool back)
    {
        ClearRows();
        if (!HasScope)
        {
            status.Text = InitialMessage();
            RefreshControls();
            return;
        }
        var grants = libraries.Where(x => x.Selected).Select(x => x.Grant.Id).ToArray();
        bool includeCurrent = current.IsChecked == true;
        using var request = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        running = request;
        RefreshControls();
        status.Text = Say("正在核对授权和检索范围…", "Checking permissions and searching…");
        LibraryQuery? input = null;
        try
        {
            input = Request();
            var ct = request.Token;
            var found = await service.FindAsync(grants,input,includeCurrent,boundary.Cursor,PageSize,ct);
            if (closed || running != request || ct.IsCancellationRequested) return;
            if (found.Total < boundary.Offset + found.Items.Length || found.Unknown < 0 ||
                found.Items.Length > PageSize || found.Items.Length == 0 && found.Cursor != null)
                throw new ReadFailure("stale_snapshot");
            if (back) pages.RemoveAt(pages.Count - 1);
            else pages.Add(found.FirstCursor==null ? boundary : new(found.FirstCursor,0));
            more = found.Cursor == null ? null : new(found.Cursor,boundary.Offset + found.Items.Length);
            ShowPage(found,input,boundary.Offset);
        }
        catch (Exception e)
        {
            if (closed || running != request) return;
            pages.Clear();
            ClearRows();
            status.Text = e is OperationCanceledException ? Say("查找已取消。", "Search cancelled.") :
                Say("未能完成本次查找。", "Search could not be completed.");
            if (e is not OperationCanceledException) Warn(Problem(e is ReadFailure failure ? failure.Code : "unknown"));
        }
        finally
        {
            if (input?.ReferencePng != null) Array.Clear(input.ReferencePng);
            if (running == request)
            {
                running = null;
                if (!closed) RefreshControls();
            }
        }
    }

    void ShowPage(LibraryResults found, LibraryQuery input, int offset)
    {
        string method = input.Mode switch
        {
            "fast" => Say("智能", "Smart"), "deep" => Say("深度", "Deep"), _ => Say("名称与目录", "Name & path")
        };
        if (input.ReferencePng != null)
            method += input.Text.Length == 0 ? Say(" · 图搜图", " · Image") : Say(" · 图文联合", " · Image + text");
        if (found.Refined) method += Say(" · 已复核", " · Refined");
        string message = found.Items.Length == 0
            ? (found.Partial ? Say("本次候选中没有匹配项", "No matching candidates in this partial search") :
                Say("所选范围内没有匹配项", "No matches in this scope"))
            : $"{offset + 1:N0}–{offset + found.Items.Length:N0}  /  {found.Total:N0}";
        if(found.RawTotal>found.Total)message+=Say($"   ·   来自 {found.RawTotal} 条记录",$"   ·   {found.RawTotal} references");
        status.Text = method + "    ·    " + message;
        var notes = new List<string>();
        if (found.Partial) notes.Add(Say("仅显示部分结果，未覆盖所有物件。", "Partial results. Not all assets are covered."));
        if (input.Mode == "deep" && !found.Refined && found.Total > 0)
            notes.Add(Say("本次候选未完成深度重排。", "Deep reranking was not completed for these candidates."));
        if (found.Unknown > 0) notes.Add(Say($"{found.Unknown:N0} 件缺少筛选信息，未列入命中。",
            $"{found.Unknown:N0} assets lacked filter evidence and were omitted."));
        if (input.Without != null) notes.Add(Say("排除描述由模型判断，请复核。", "Review the model’s exclusion judgments."));
        Warn(string.Join("  ",notes));
        pageNumber.Text = Say($"第 {pages.Count:N0} 页", $"Page {pages.Count:N0}");
        VisibleHits = found.Items.ToArray();
        StackPanel? collapsed = null;
        string? previousGroup = null;
        int ordinal = 0;
        foreach (var item in VisibleHits)
        {
            var name = Line(item.Name);
            name.FontWeight = FontWeight.SemiBold;
            var summary = Row("1.45*,*,Auto",name,Line(item.Pack,13,Amber),
                Line(KindName(item.Kind) + (item.HeightMm is int mm ? $"    {mm:N0} mm" :
                    Say("    高度未知", "    Height unknown")),12,Muted));
            var count=item.Copies>1?Say($"   ·   {item.Copies} 个副本",$"   ·   {item.Copies} copies"):"";
            string group = item.Group switch
            {
                "exact" => Say("准确 · 已确认标题", "Confirmed title"),
                "alternative" => Say("相似备选", "Alternative"),
                "review" => Say("待核实", "Needs review"),
                "related" => Say("相关线索", "Related"),
                _ => ""
            };
            string evidence = item.View switch
            {
                "source_preview" => Say("原始预览", "Source preview"),
                "orbit_0" or "orbit_120" or "orbit_240" => Say("视角 ", "View ") + item.View[6..] + "°",
                _ => ""
            };
            if (item.Rank != null) count += $"   ·   {group}   {evidence}   #{item.Rank}";
            if(item.WidthMm is int width)count+=Say($"   宽 {width} mm",$"   W {width} mm");
            if(item.FileFormat!=null)count+="   "+item.FileFormat;
            if(item.MainColor!=null && StudioWindow.ColorFamilies.Contains(item.MainColor))
                count+="   "+SceneTrove.Presentation.AttributeLabels.Label(item.MainColor);
            var location = Line(item.Library + "  ·  " + ShortId(item.Asset.LibraryId)+count,12,Muted);
            ToolTip.SetTip(location,location.Text);
            var path = new SelectableTextBlock { Text=item.RelativePath, FontSize=12, Foreground=Muted,
                VerticalAlignment=VerticalAlignment.Center, TextTrimming=TextTrimming.CharacterEllipsis };
            ToolTip.SetTip(path,item.RelativePath);
            var detail = Row("*,1.6*",location,path);
            var entry = Sections("Auto,Auto",summary,detail);
            entry.RowSpacing = 4;
            var tile = new Border { Width=62, Height=56, Background=Rail, CornerRadius=new CornerRadius(4),
                ClipToBounds=true, Child=Line("–", 14, Muted) };
            if (item.Thumbnail is { Length: > 0 } png)
            {
                using var stream = new MemoryStream(png, false);
                var bitmap = new Avalonia.Media.Imaging.Bitmap(stream);
                images.Add(bitmap);
                tile.Child = new Image { Source=bitmap, Stretch=Stretch.Uniform };
            }
            entry.VerticalAlignment = VerticalAlignment.Center;
            if (item.Group != previousGroup)
            {
                collapsed = null;
                if (item.Group is "alternative" or "related" or "review" && input.ReferencePng == null)
                {
                    collapsed = new StackPanel();
                    var countOnPage = VisibleHits.Count(i => i.Group == item.Group);
                    results.Children.Add(new Expander { Header=$"{group}  ·  {countOnPage}", Content=collapsed,
                        HorizontalContentAlignment=HorizontalAlignment.Stretch, HorizontalAlignment=HorizontalAlignment.Stretch });
                }
                previousGroup = item.Group;
            }
            var collect=Action("CrossPick"+ordinal++,Say("入篮","Add"),"flat");
            collect.IsVisible=service is ISharedBasket;
            collect.Click+=async (_,_)=>await UseBasketAsync(item);
            (collapsed?.Children ?? results.Children).Add(new Border { Child=Row("Auto,*,Auto",tile,entry,collect), Padding=new Thickness(2,6,10,6),
                BorderBrush=Divider, BorderThickness=new Thickness(0,0,0,1) });
        }
    }
}
