using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using Shijing.Contracts;
using Shijing.Presentation;

namespace Shijing.Wpf;

public partial class ReferencePanel : UserControl
{
    readonly Workspace model;
    readonly Search scope;
    readonly Action<string,BitmapSource> done;
    readonly CancellationTokenSource cancel=new();
    Asset? library;
    LocalInput? file;
    bool working,ready;
    int revision;
    static readonly string[] Routes=["similar","combined","split","dual","neighbors"];

    public ReferencePanel(Workspace model,Asset? source,Search scope,Action<string,BitmapSource> done)
    {
        InitializeComponent();
        this.model=model;
        this.scope=scope;
        this.done=done;
        library=source;
        Method.SelectionChanged+=(_,_)=>UpdateControls();
        if(model.CanManagePacks)Method.Items.Remove(Extra);
        Method.SelectedIndex=0;
        Loaded+=LoadedPanel;
        Unloaded+=(_,_)=>{
            cancel.Cancel();
            Preview.Source=null;
            file=null;
        };
    }
    async void LoadedPanel(object sender,RoutedEventArgs args)
    {
        var stamp=revision;
        try{
            var state=await model.ModelStatus();
            if(!IsLoaded)return;
            int code=(state.Active??0)&15;
            Native.IsEnabled=code==1;
            Extra.IsEnabled=code==3;
            Dual.IsEnabled=code is 1 or 4;
            ready=code>0;
            if(!ready){Notice.Text=TextOf("请先在智能搜索中建立索引，等到当前索引可用。");return;}
            if(library is {} item && stamp==revision){
                var image=await model.ThumbnailAsync(item,cancel.Token);
                var bitmap=await Task.Run(()=>PreviewCache.Decode(image,208),cancel.Token);
                if(stamp!=revision || !IsLoaded)return;
                if(bitmap==null){Notice.Text=TextOf("这件物件没有可用的预览图。");return;}
                ShowImage(bitmap,item.Name,TextOf("库内参考图  ·  找相似会复用已建索引"));
            }
            UpdateControls();
        }catch(OperationCanceledException){}
        catch(Exception){if(IsLoaded)Notice.Text=TextOf("索引或参考物件已变化，请刷新后重试。");}
    }
    void UpdateControls()
    {
        bool modify=Method.SelectedIndex is 1 or 2;
        Words.Visibility=modify?Visibility.Visible:Visibility.Collapsed;
        Go.IsEnabled=ready && !working && Preview.Source!=null && Method.SelectedItem is ComboBoxItem {IsEnabled:true};
        Go.Content=modify?TextOf("按修改要求查找"):TextOf("查找相似物件");
        Pick.IsEnabled=Method.IsEnabled=Modifier.IsEnabled=!working;
        Progress.Visibility=working?Visibility.Visible:Visibility.Collapsed;
    }
    void ShowImage(BitmapSource image,string name,string type)
    {
        Preview.Source=image;
        Placeholder.Visibility=Visibility.Collapsed;
        Title.Text=name;
        Format.Text=type;
        Notice.Text=scope.Without.Length>0?TextOf("已启用排除描述，请核对实际候选。"):TextOf("尺寸和类型沿用当前筛选，未确认的外观可能出现误判。");
        UpdateControls();
    }
    async void Choose(object sender,RoutedEventArgs args)
    {
        var picker=new OpenFileDialog{Filter=TextOf("PNG 或 JPEG 图片|*.png;*.jpg;*.jpeg"),Multiselect=false,CheckFileExists=true,
            Title=TextOf("选一张参考图"),AddToRecent=false,DereferenceLinks=false};
        if(picker.ShowDialog(Window.GetWindow(this))==true)await SelectImageAsync(picker.FileName);
    }
    public async Task SelectImageAsync(string path)
    {
        if(working)return;
        var stamp=++revision;
        file=null;
        library=null;
        Preview.Source=null;
        Title.Text=TextOf("读取本机图片…");
        Placeholder.Visibility=Visibility.Visible;
        UpdateControls();
        try{
            var input=LocalInput.Select(path);
            var bytes=await input.ReadAsync(cancel.Token);
            BitmapSource picture;
            try{picture=await Task.Run(()=>LocalInput.Preview(bytes),cancel.Token);}
            finally{Array.Clear(bytes);}
            if(stamp!=revision || !IsLoaded)return;
            file=input;
            ShowImage(picture,Path.GetFileName(path),TextOf("外部图片  ·  使用本机 CPU 编码"));
        }
        catch(OperationCanceledException){}
        catch(Exception){
            if(stamp!=revision || !IsLoaded)return;
            Title.Text=TextOf("未载入图片");
            Notice.Text=TextOf("请用可读的本机 PNG 或 JPEG 单张图片，每边至多 2,048 像素，文件至多 8 MiB。");
        }
    }
    async void Run(object sender,RoutedEventArgs args)
    {
        if(working || !Go.IsEnabled)return;
        string mode=Routes[Method.SelectedIndex];
        var edit=mode is "combined" or "split";
        string text=edit?Modifier.Text.Trim():"";
        if(edit && text.Length==0){Notice.Text=TextOf("请写下希望保留或改变的特征。");Modifier.Focus();return;}
        var disk=file;
        byte[]? bytes=null;
        working=true;
        UpdateControls();
        Notice.Text=(disk!=null || mode=="combined")?TextOf("正在用 CPU 计算图片特征，首次加载需要多等一会儿。"):TextOf("正在核对范围并排除近重复…");
        try{
            if(disk!=null)bytes=await disk.ReadAsync(cancel.Token);
            if(Preview.Source is not BitmapSource preview)return;
            await model.FindPictureAsync(scope,library,bytes,mode,text,cancel.Token,
                disk==null?null:disk.Current,disk==null?null:disk.ReadAsync);
            if(IsLoaded)done(text,preview);
        }
        catch(OperationCanceledException){if(IsLoaded)Notice.Text=TextOf("查找已取消或超时。");}
        catch(CoreError failure){
            Notice.Text=failure.Code switch{
                "NotVisible"=>TextOf("参考物件不在当前范围内，或原图已不可用。"),
                "ProviderUnavailable"=>TextOf("当前索引或本机组件无法完成这次图片检索，请检查索引状态。"),
                "InvalidInput"=>TextOf("图片或修改要求无效，请重新选择。"),
                "Busy"=>TextOf("本机正在处理其他请求，请稍后重试。"),
                _=>TextOf("来源、授权或索引已变化，请刷新后再选图。")
            };
        }
        catch(Exception){if(IsLoaded)Notice.Text=TextOf("这张图片已变化或无法读取，请重新选择。");}
        finally{if(bytes!=null)Array.Clear(bytes);working=false;UpdateControls();}
    }
    void Dismiss(object sender,RoutedEventArgs args)
    {
        cancel.Cancel();
        Window.GetWindow(this)?.Close();
    }
}

public partial class MainWindow
{
    void Similar(object sender,RoutedEventArgs e)=>PictureOptions(Model.Detail?.Item);
    void PictureOptions(Asset? source)
    {
        if(!Model.SupportsPictures){Model.Notify(TextOf("本机图片检索组件不可用。"));return;}
        var f=PackRegion.IsVisible?new Search("",[]):Model.Filter;
        var scope=f with {Reference=null,Without=Model.Without,Mode=Model.MatchMode};
        var revision=draftRevision;
        var panel=new ReferencePanel(Model,source,scope,(text,preview)=>{
            if(revision==draftRevision)Query.Text=text;
            displayed=Model.PictureId;
            CurrentImage.Source=preview;
            CloseSidebar();
            HidePacks();
            Panel?.Close();
            UpdateTools();
        });
        if((Model.HasPicture || Model.KeptModifier!=null) && Query.Text.Trim().Length>0)
        {
            panel.Modifier.Text=Query.Text;
            panel.Method.SelectedIndex=Model.PictureMode=="combined"?1:2;
        }
        Sheet(TextOf("拾景 · 用图找物件"),IsEnglish?588:540,665,panel);
    }
    async Task RemovePicture()
    {
        await Model.ClearPictureAsync();
        UpdateTools();
    }
}
