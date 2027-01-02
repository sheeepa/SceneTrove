using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using SceneTrove.Adapters.Platform;
using SceneTrove.Contracts;
using SceneTrove.Kernel;
using SceneTrove.Presentation.Shell;
using System.Text.Json;
using static SceneTrove.Studio.Language;

namespace SceneTrove.Studio;

internal sealed class DesktopExchange(StudioWindow window,StudioShell model,LibraryDialogs library)
{
    IClipboard Clipboard=>window.Clipboard??throw new ReadFailure("not_available");

    public void BindReference(TextBox query)
    {
        DragDrop.SetAllowDrop(query,true);
        query.AddHandler(DragDrop.DragOverEvent,Inspect,RoutingStrategies.Bubble,true);
        query.AddHandler(DragDrop.DropEvent,Drop,RoutingStrategies.Bubble,true);
    }

    static string? ImagePath(IDataTransfer input)
    {
        if(!input.Contains(DataFormat.File))return null;
        var names=FileDialogs.LocalPaths(input);
        return names is [var name] && Path.GetExtension(name).ToLowerInvariant() is ".png" or ".jpg" or ".jpeg"?name:null;
    }

    void Inspect(object? sender,DragEventArgs e)
    {
        if(!e.DataTransfer.Contains(DataFormat.File))return;
        e.Handled=true;
        try
        {
            e.DragEffects=!model.Tasks.Busy && !model.Gallery.AtPacks && ImagePath(e.DataTransfer)!=null?
                e.DragEffects&DragDropEffects.Copy:DragDropEffects.None;
        }
        catch {e.DragEffects=DragDropEffects.None;}
    }

    void Drop(object? sender,DragEventArgs e)
    {
        if(!e.DataTransfer.Contains(DataFormat.File))return;
        e.Handled=true;
        string? path;
        try {path=ImagePath(e.DataTransfer);}
        catch {path=null;}
        if(path==null || model.Gallery.AtPacks || model.Tasks.Busy || !e.DragEffects.HasFlag(DragDropEffects.Copy))
        {
            e.DragEffects=DragDropEffects.None;
            model.Inform(Say("请向查找框拖入一张 PNG 或 JPEG 图片。","Drop one PNG or JPEG image into the search field."));
            return;
        }
        e.DragEffects=DragDropEffects.Copy;
        window.Run(()=>library.PictureAsync(false,()=>ReferenceFile.ReadAsync(path,default)));
    }

    public Task PasteAsync()=>library.PictureAsync(false,async ()=>
    {
        using var input=await Clipboard.TryGetDataAsync()??throw new ReadFailure("invalid_input");
        return await ReadPictureAsync(input);
    });

    internal static async Task<byte[]> ReadPictureAsync(IAsyncDataTransfer input)
    {
        using var image=await input.TryGetBitmapAsync();
        if(image==null)
        {
            var files=await input.TryGetFilesAsync();
            if(files==null)throw new ReadFailure("invalid_input");
            var selected=files.ToArray();
            try
            {
                if(selected is not [IStorageFile file] || file.TryGetLocalPath() is not {} path)
                    throw new ReadFailure("invalid_input");
                return await ReferenceFile.ReadAsync(path,default);
            }
            finally {foreach(var entry in selected)entry.Dispose();}
        }
        var size=image.PixelSize;
        if(size.Width<1 || size.Height<1 || (long)size.Width*size.Height>16777216)throw new ReadFailure("over_budget");
        using var encoded=new MemoryStream();
        image.Save(encoded,PngBitmapEncoderOptions.Default);
        if(encoded.Length is <1 or >ReferenceFile.Maximum)throw new ReadFailure("over_budget");
        return encoded.ToArray();
    }

    public Task OpenAsync(bool choose)=>OpenAsync(choose,(path,picker)=>picker
        ?Task.FromResult(AssociatedFiles.Choose(window.TryGetPlatformHandle()?.Handle??IntPtr.Zero,path))
        :window.Launcher.LaunchFileInfoAsync(new FileInfo(path)));

    internal async Task OpenAsync(bool choose,Func<string,bool,Task<bool>> launch)
    {
        var picks=await model.SelectedReferencesAsync();
        if(picks.Length!=1)throw new ReadFailure("invalid_input");
        var transfer=model.Transfer??throw new ReadFailure("not_available");
        string location;
        using(var preview=await transfer.OriginalsAsync(picks,false,default))location=preview.Names.Single();
        if(!AssociatedFiles.Supported(location))throw new ReadFailure("unsupported_file");
        var prompt=choose?Say("选择打开方式","Open with"):Say("用默认应用打开","Open in default application");
        if(!await Dialogs.AskAsync(window,prompt,location+Environment.NewLine+Say(
            "只打开可信文件。外部应用会读取原件，并可能改动它。","Open only trusted files. The external application can read and modify the original."),
            Say("继续打开","Continue")))return;
        if(!(await model.SelectedReferencesAsync()).SequenceEqual(picks))throw new ReadFailure("stale_snapshot");
        using var files=await transfer.OriginalsAsync(picks,false,default);
        if(files.Names.Single()!=location)throw new ReadFailure("source_changed");
        if(!await launch(location,choose))model.Inform(Say("未打开文件。","The file was not opened."));
    }

    internal static string Technical(Asset item,PackageInfo? info)=>JsonSerializer.Serialize(new {
        name=item.Name,format=item.Attributes?.Format,kind=item.Kind,form=item.Form,revision=item.Rev,
        width_mm=item.Attributes?.WidthMm,height_mm=item.HeightMm,depth_mm=item.Attributes?.DepthMm,
        width_px=info?.Representation?.Width,height_px=info?.Representation?.Height,alpha=info?.Representation?.Alpha,
        triangles=info?.Triangles,material_slots=info?.Slots,lods=info?.Lods,
        components=item.Components,main_color=item.Attributes?.MainColor,color_hex=item.Attributes?.Hex,
        offline=item.OfflineCheckedUtc.HasValue},new JsonSerializerOptions{WriteIndented=true,Encoder=System.Text.Encodings.Web.JavaScriptEncoder.Create(System.Text.Unicode.UnicodeRanges.All)});

    public Task CopyAsync(string action)=>CopyAsync(action,async data=>
    {
        var target=Clipboard;
        await target.SetDataAsync(data);
        await target.FlushAsync();
    });

    internal async Task CopyAsync(string action,Func<DataTransfer,Task> send)
    {
        var desk=model.Desk;
        var start=desk.ViewEpoch;
        var picks=await model.SelectedReferencesAsync();
        if(picks.Length!=1)
        {
            model.Inform(Say("请只选择一件。","Select a single item."));
            return;
        }
        var chosen=picks[0];
        var card=await desk.ResolveAsync(chosen.AssetId)??throw new ReadFailure("not_available");
        var item=card.Asset;
        async Task Current()
        {
            if(!(await model.SelectedReferencesAsync()).SequenceEqual(picks) || !desk.Online || start!=desk.ViewEpoch ||
                chosen.LibraryId!=model.LibraryId || item.Rev!=chosen.Revision)throw new ReadFailure("stale_snapshot");
        }
        async Task TextAsync(string value)
        {
            var data=new DataTransfer();
            data.Add(DataTransferItem.CreateText(value));
            await send(data);
        }
        if(action=="copyPath")
        {
            var service=model.Transfer??throw new ReadFailure("not_available");
            using var offer=await service.OriginalsAsync(picks,true,default);
            await Current();
            await TextAsync(offer.Names.Single());
        }
        else if(action=="copyPreview")
        {
            byte[] bytes=await desk.ThumbnailAsync(item,default);
            if(bytes.Length is <1 or >ReferenceFile.Maximum)throw new ReadFailure("no_preview");
            using var buffer=new MemoryStream(bytes,false);
            using var picture=new Bitmap(buffer);
            await Current();
            var data=new DataTransfer();
            var entry=new DataTransferItem();
            entry.SetBitmap(picture);
            data.Add(entry);
            await send(data);
        }
        else
        {
            string text=action switch
            {
                "copyName"=>item.Name,
                "copyTechnical"=>Technical(item,await desk.InspectPackageAsync(item)),
                _=>throw new ReadFailure("invalid_input")
            };
            await Current();
            await TextAsync(text);
        }
        model.Inform(Say("已复制到剪贴板。","Copied to clipboard."));
    }
}
