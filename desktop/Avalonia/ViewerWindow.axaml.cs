using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;
using static SceneTrove.Studio.Language;

namespace SceneTrove.Studio;

public sealed partial class ViewerWindow : Window
{
    readonly IModelViewer? service;
    readonly Func<CancellationToken,Task<byte[]>>? still;
    readonly AssetReference item;
    readonly CancellationTokenSource lifetime=new();
    readonly DispatcherTimer review=new(){Interval=TimeSpan.FromSeconds(2)};
    readonly DispatcherTimer settle=new(){Interval=TimeSpan.FromMilliseconds(140)};
    CancellationTokenSource? drawing;
    IModelDocument? document;
    MaterialViewport? viewport;
    internal MaterialViewport? ActiveViewport=>viewport;
    internal bool UseDesktopGraphics {get;init;}=Application.Current?.ApplicationLifetime is
        Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime;
    readonly DispatcherTimer startup=new(){Interval=TimeSpan.FromSeconds(12)};
    Bitmap? image;
    Point? origin;
    bool moveQueued;
    bool pan,checking,editing=true,closed,saving;
    long serial;
    public bool CoverChanged {get;private set;}
    internal CameraPose Pose {get;private set;}=new();
    internal int Presented {get;private set;}
    internal bool Released=>closed && document==null && image==null && viewport==null;

    public ViewerWindow(IModelViewer access,AssetReference asset,string name,Func<CancellationToken,Task<byte[]>> fallback) : this()
    {
        service=access;item=asset;still=fallback;Subject.Text=name;
    }

    public ViewerWindow()
    {
        InitializeComponent();
        Heading.Text=Title=Say("三维查看","3D viewer");
        Reset.Content=Say("复位","Reset");
        Finish.Content=Say("关闭","Close");
        ViewTitle.Text=Say("表面显示","Surface");
        LightTitle.Text=Say("灯光","Lighting");
        SlotTitle.Text=Say("材质槽","Material slot");
        Front.Content=Say("正面","Front");
        Back.Content=Say("背面","Back");
        TopView.Content=Say("顶面","Top");
        Save.Content=Say("用当前视角作封面","Save view as cover");
        Original.Content=Say("恢复默认封面","Restore default cover");
        Modes.ItemsSource=new[]{Say("材质","Material"),Say("白模","Clay"),Say("线框","Wireframe"),
            Say("面法线","Face normals"),Say("UV 棋盘","UV checker")};
        Lights.ItemsSource=new[]{Say("柔光棚","Studio"),Say("日光","Daylight"),Say("傍晚","Evening")};
        Modes.SelectedIndex=Lights.SelectedIndex=0;
        Help.Text=Say("左拖旋转   ·   右拖或 Shift + 拖动平移   ·   滚轮缩放   ·   方向键微调   ·   F 复位   ·   1–5 切换表面",
            "Drag to orbit    ·    Right or Shift + drag to pan    ·    Wheel to zoom    ·    Arrows to adjust    ·    F to reset    ·    1–5 for surfaces");
        Reason.Text=Say("正在核对模型与贴图…","Checking model and maps…");
        ViewLabel.Text="3D";
        Stage.SizeChanged+=(_,_)=>RefreshView(true);
        Stage.PointerCaptureLost+=(_,_)=>{origin=null;settle.Start();};
        settle.Tick+=(_,_)=>{settle.Stop();RefreshView(false);};
        review.Tick+=async(_,_)=>await CheckAsync();
        startup.Tick+=async(_,_)=>
        {
            startup.Stop();
            if(!closed && viewport is {Frames:0}) await FailedAsync(new ReadFailure("context_lost"),true);
        };
        Opened+=async(_,_)=>await OpenAsync();
        Closed+=async(_,_)=>
        {
            closed=true;
            review.Stop();settle.Stop();drawing?.Cancel();lifetime.Cancel();
            Replace(null);
            await ReleaseAsync();
        };
    }

    async Task ReleaseAsync()
    {
        startup.Stop();
        if(viewport is {} active)
        {
            viewport=null;
            active.Retire();
            Stage.Children.Remove(active);
        }
        var old=document;document=null;
        if(old!=null) await old.DisposeAsync();
    }

    void Replace(Bitmap? next)
    {
        var previous=image;
        image=next;
        Frame.Source=next;
        previous?.Dispose();
    }

    void MessageText(string value)
    {
        Message.IsVisible=value.Length!=0;
        Reason.Text=value;
    }

    async Task CheckAsync()
    {
        if(checking || closed || saving || document is not {} current) return;
        checking=true;
        try {await current.ValidateAsync(lifetime.Token);}
        catch(Exception) {if(!closed && document==current) await FailedAsync(null,false);}
        finally {checking=false;}
    }

    async Task FailedAsync(Exception? error,bool allowStill)
    {
        review.Stop();settle.Stop();
        drawing?.Cancel();
        serial++;
        Panel.IsEnabled=false;
        Replace(null);
        await ReleaseAsync();
        if(closed) return;
        string reason=error switch
        {
            ReadFailure { Code:"unverified_shader" or "unverified_worker" }=>Say("无法确认三维组件，请核对应用文件。","Verify the local 3D components."),
            ReadFailure { Code:"context_lost" }=>Say("三维设备不可用，已退回静图。","3D device unavailable. Using a still preview."),
            ReadFailure { Code:"incomplete_dependencies" }=>Say("缺少材质或贴图，请核对依赖。","Check missing materials or maps."),
            ReadFailure { Code:"budget" or "over_budget" or "render_budget" }=>Say("模型超出查看预算。","The model exceeds the viewer budget."),
            ReadFailure { Code:"unsupported_file" }=>Say("此文件没有可用的静态网格。","No supported static mesh was found."),
            _=>Say("文件或授权已变更，或网格不可读。请刷新并重新打开。","Files, access or mesh data could not be verified. Refresh and reopen.")
        };
        ViewLabel.Text=Say("三维不可用","3D unavailable");
        MessageText(reason);
        if (!allowStill || still==null) return;
        try
        {
            var png=await still(lifetime.Token);
            if (closed || png.Length==0) return;
            using var stream=new MemoryStream(png,false);
            Replace(new Bitmap(stream));
            ViewLabel.Text=Say("静态预览","Still preview");
            Message.VerticalAlignment=Avalonia.Layout.VerticalAlignment.Bottom;
        }
        catch(Exception) { /* A missing static preview must not hide the geometry error. */ }
    }

    async Task OpenAsync()
    {
        if (service==null || closed) return;
        try
        {
            var opened=await service.OpenAsync(item,lifetime.Token);
            if(closed){await opened.DisposeAsync();return;}
            document=opened;
            var s=opened.Summary;
            Slots.ItemsSource=new[]{Say("全部材质","All materials")}.Concat(s.Slots.Select((v,i)=>$"{i+1}   {v}")).ToArray();
            Slots.SelectedIndex=0;
            string dimensions=s.Axes.All(v=>v!=null)?string.Join(" × ",s.Axes)+" mm":
                s.Raw!=null ? string.Join(" × ",s.Raw.Select(v=>v.ToString("0.####")))+Say("（单位待核）"," (unit unknown)") :
                Say("尺寸待核","Dimensions unknown");
            string reader=s.Reader switch {"clay.4"=>"Clay", "sharp-gltf"=>"SharpGLTF",
                _=>Say("兼容读取","Compatibility")};
            Facts.Text=s.Format+"   ·   "+s.Basis+"\n"+reader+
                (s.GeneratedNormals?Say("   ·   已生成法线","   ·   Normals generated"):"")+"\n"+dimensions+"\n"+
                Say($"{s.Triangles:N0} 三角面   ·   {s.Positions:N0} 顶点位置",$"{s.Triangles:N0} triangles  ·  {s.Positions:N0} positions")+"\n"+
                Say($"{s.Slots.Length} 材质槽   ·   {s.Textures} 张预览贴图",$"Slots {s.Slots.Length}  ·  Preview maps {s.Textures}");
            Maps.Text=(s.Maps.Length==0?Say("无外部贴图记录","No external maps listed"):string.Join("\n",s.Maps))+
                "\n"+Say("显示基础色与简化灯光，不还原引擎材质。","Base color with simplified lighting. Engine shading may differ.");
            if(opened is IViewedSurface surface && UseDesktopGraphics &&
                await surface.AcquireAsync(lifetime.Token) is {} scene)
            {
                if(closed || document!=opened) return;
                Maps.Text=string.Join("\n",s.Maps)+"\n"+Say(
                    "静态 PBR · 预览使用缩小贴图，遮蔽只读取明确绑定的通道。灯光为本地浮点环境。",
                    "Static PBR · Reduced maps, explicit occlusion only. Local floating-point environment.");
                viewport=new MaterialViewport(scene,PresentedFrame);
                Stage.Children.Insert(0,viewport);
                Save.IsEnabled=false;
                startup.Start();
            }
            Original.IsEnabled=s.HasCustomCover;
            Panel.IsEnabled=true;
            editing=false;
            review.Start();
            Stage.Focus();
            RefreshView(false);
        }
        catch(Exception ex){if(!closed)await FailedAsync(ex,true);}
    }

    async void PresentedFrame(MaterialViewport sender,Exception? error)
    {
        if(closed || sender!=viewport)return;
        startup.Stop();
        if(error!=null)
        {
            await FailedAsync(new ReadFailure("context_lost"),true);
            return;
        }
        if(Pose.Mode!=MeshMode.Material || document==null)return;
        Presented++;
        Save.IsEnabled=true;
        MessageText("");
    }

    void DrawAxis()
    {
        Axis.Children.Clear();
        double yaw=Pose.Orbit*Math.PI/180,pitch=Pose.Tilt*Math.PI/180;
        void Add(string text,string rgb,double x,double y)
        {
            var brush=Brush.Parse(rgb);
            Axis.Children.Add(new Line{StartPoint=new(39,39),EndPoint=new(39+x*24,39+y*24),Stroke=brush,StrokeThickness=2});
            var label=new TextBlock{Text=text,FontSize=11,Foreground=brush};
            Canvas.SetLeft(label,35+x*32);Canvas.SetTop(label,31+y*32);Axis.Children.Add(label);
        }
        Add("X","#F38F75",Math.Cos(yaw),Math.Sin(yaw)*Math.Sin(pitch));
        Add("Y","#9ACF98",Math.Sin(yaw),-Math.Cos(yaw)*Math.Sin(pitch));
        Add("Z","#8DBFFC",0,-Math.Cos(pitch));
    }

    async void RefreshView(bool moving)
    {
        if (document is not {} current || editing || closed || saving || Stage.Bounds.Width<64 || Stage.Bounds.Height<64) return;
        if (moving && drawing!=null)
        {
            moveQueued=true;
            settle.Stop();settle.Start();
            return;
        }
        moveQueued=false;
        long version=++serial;
        drawing?.Cancel();
        using var frame=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        drawing=frame;
        if (moving){settle.Stop();settle.Start();}
        var pose=Pose;
        ZoomValue.Text=pose.Scale.ToString("0%");
        ViewLabel.Text=Modes.SelectedItem+"    /    "+Lights.SelectedItem+$"    ·    {pose.Orbit:0}°   {pose.Tilt:0}°";
        DrawAxis();
        try
        {
            if(viewport is {} gpu)
            {
                gpu.IsVisible=pose.Mode==MeshMode.Material;
                if(gpu.IsVisible)
                {
                    Replace(null);
                    ViewLabel.Text="PBR  ·  "+ViewLabel.Text;
                    await current.ValidateAsync(frame.Token);
                    if (!closed && version==serial && gpu==viewport && document==current)
                        gpu.ShowPose(pose);
                    return;
                }
            }
            if(moving) await Task.Delay(5,frame.Token);
            double ratio=Math.Min(1.5,(moving?510:1190)/Math.Max(Stage.Bounds.Width,Stage.Bounds.Height));
            var rendered=await current.RenderAsync(pose,Math.Max(64,(int)(Stage.Bounds.Width*ratio)),
                Math.Max(64,(int)(Stage.Bounds.Height*ratio)),frame.Token);
            if (closed || version!=serial || frame.IsCancellationRequested || document!=current) return;
            var bitmap=new WriteableBitmap(new PixelSize(rendered.Width,rendered.Height),new Vector(96,96),
                PixelFormat.Bgra8888,AlphaFormat.Opaque);
            using(var pixels=bitmap.Lock())
            {
                for(int y=0;y<rendered.Height;y++)
                    Marshal.Copy(rendered.Bgra,y*rendered.Width,pixels.Address+y*pixels.RowBytes,rendered.Width);
            }
            Replace(bitmap);
            Presented++;
            Save.IsEnabled=rendered.Visible>20 && (pose.Mode!=MeshMode.Uv || current.Summary.HasUv);
            MessageText(rendered.Visible==0 ? Say("当前视角下无可见面。按 F 复位。","No visible surfaces. Press F to reset.") :
                pose.Mode==MeshMode.Uv && !current.Summary.HasUv ? Say("没有可用的 UV。","UV data unavailable."):"");
        }
        catch(OperationCanceledException) when(frame.IsCancellationRequested) {}
        catch(Exception ex){if(!closed && version==serial) await FailedAsync(ex,true);}
        finally
        {
            if(drawing==frame)
            {
                drawing=null;
                if(moveQueued && !closed && !saving && document!=null) RefreshView(true);
            }
        }
    }

    void Update(CameraPose next,bool moving=false)
    {
        Pose=next with {Orbit=next.Orbit%360,Tilt=Math.Clamp(next.Tilt,-89.9f,89.9f),Scale=Math.Clamp(next.Scale,0.15f,8f),
            PanX=Math.Clamp(next.PanX,-2,2),PanY=Math.Clamp(next.PanY,-2,2)};
        RefreshView(moving);
    }
    void Change(object? sender,SelectionChangedEventArgs e)
    {
        if(!editing && Modes.SelectedIndex>=0 && Lights.SelectedIndex>=0 && Slots.SelectedIndex>=0)
            Update(Pose with {Mode=(MeshMode)Modes.SelectedIndex,Light=(LightRig)Lights.SelectedIndex,Slot=Slots.SelectedIndex-1});
    }
    void BeginMotion(object? sender,PointerPressedEventArgs e)
    {
        if(document==null || saving) return;
        origin=e.GetPosition(Stage);
        pan=e.KeyModifiers.HasFlag(KeyModifiers.Shift) || !e.GetCurrentPoint(Stage).Properties.IsLeftButtonPressed;
        Stage.Focus();
        e.Pointer.Capture(Stage);
        e.Handled=true;
    }
    void MoveCamera(object? sender,PointerEventArgs e)
    {
        if (origin is not {} last || saving) return;
        var point=e.GetPosition(Stage);origin=point;
        float dx=(float)(point.X-last.X),dy=(float)(point.Y-last.Y);
        float extent=(float)Math.Max(1,Math.Min(Stage.Bounds.Width,Stage.Bounds.Height));
        Update(pan?Pose with {PanX=Pose.PanX+dx/extent,PanY=Pose.PanY+dy/extent}:
            Pose with {Orbit=Pose.Orbit-dx*0.45f,Tilt=Pose.Tilt+dy*0.45f},true);
    }
    void EndMotion(object? sender,PointerReleasedEventArgs e)
    {
        if(origin==null) return;
        origin=null;e.Pointer.Capture(null);
        settle.Stop();RefreshView(false);
    }
    void Wheel(object? sender,PointerWheelEventArgs e)
    {
        Update(Pose with {Scale=Pose.Scale*MathF.Pow(1.12f,(float)e.Delta.Y)},true);e.Handled=true;
    }
    void Orient(object? sender,RoutedEventArgs e)
    {
        Update((sender as Button)?.Tag switch
        {
            "front"=>Pose with {Orbit=0,Tilt=0},"back"=>Pose with {Orbit=180,Tilt=0},"top"=>Pose with {Orbit=0,Tilt=89.9f},
            "in"=>Pose with {Scale=Pose.Scale*1.25f},_=>Pose with {Scale=Pose.Scale/1.25f}
        });
    }
    void ResetClick(object? sender,RoutedEventArgs e)
    {
        editing=true;
        Modes.SelectedIndex=Lights.SelectedIndex=Slots.SelectedIndex=0;
        editing=false;
        Update(new());
    }
    void Shortcut(object? sender,KeyEventArgs e)
    {
        if(e.Key==Key.Escape){Close();return;}
        if(saving || document==null || e.Source is ComboBox) return;
        switch(e.Key)
        {
            case Key.F or Key.Home: ResetClick(null,e);break;
            case Key.Left: Update(Pose with {Orbit=Pose.Orbit-10});break;
            case Key.Right: Update(Pose with {Orbit=Pose.Orbit+10});break;
            case Key.Up: Update(Pose with {Tilt=Pose.Tilt+10});break;
            case Key.Down: Update(Pose with {Tilt=Pose.Tilt-10});break;
            case >=Key.D1 and <=Key.D5: Modes.SelectedIndex=(int)e.Key-(int)Key.D1;break;
            default:return;
        }
        e.Handled=true;
    }
    async void SaveClick(object? sender,RoutedEventArgs e)
    {
        if (saving || document is not {} current) return;
        saving=true;Panel.IsEnabled=false;
        try
        {
            var selected=sender==Original?null:Pose;
            if (selected is {Mode:MeshMode.Material} && viewport is {} gpu && current is IViewedSurface surface)
            {
                await current.ValidateAsync(lifetime.Token);
                var captured=await gpu.CaptureAsync(lifetime.Token);
                if(closed || gpu!=viewport || document!=current || selected!=Pose) return;
                await surface.SaveCaptureAsync(captured,lifetime.Token);
            }
            else await current.SetCoverAsync(selected,lifetime.Token);
            if(closed) return;
            CoverChanged=true;
            Original.IsEnabled=current.Summary.HasCustomCover;
            Feedback.Text=selected==null?Say("已恢复原预览","Default preview restored"):
                Say("已在资料库保存方形封面","Square cover saved in this library");
        }
        catch(OperationCanceledException) when(closed){}
        catch(Exception){if(!closed)Feedback.Text=Say("保存失败，请核对文件和修订。","Could not save. Check file and revision.");}
        finally {saving=false;Panel.IsEnabled=document!=null;}
    }
    void CloseClick(object? sender,RoutedEventArgs e)=>Close();
}
