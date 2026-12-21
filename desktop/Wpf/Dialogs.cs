using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Shijing.Contracts;
using Shijing.Presentation;

namespace Shijing.Wpf;

public partial class MainWindow
{
    static TextBlock Text(string? content,double size=14) => new()
    {
        Text=content??"",FontSize=size,TextWrapping=TextWrapping.Wrap,Margin=new(5,6,5,6),
        Foreground=Brushes.Gainsboro,VerticalAlignment=VerticalAlignment.Center
    };
    Window Sheet(string title,int width,int height,FrameworkElement content)
    {
        var initiator=System.Windows.Input.FocusManager.GetFocusedElement(this) as FrameworkElement;
        Panel?.Close();
        if (Panel is {IsVisible:true}){ Panel.Activate(); return Panel; }
        var dialog=new Window{Title=title,Owner=this,ShowInTaskbar=false,Width=Math.Min(width,SystemParameters.WorkArea.Width),
            Height=Math.Min(height,SystemParameters.WorkArea.Height),MinHeight=280,MinWidth=430,
            Background=Background,Foreground=Foreground,FontFamily=FontFamily,FontSize=FontSize,
            WindowStartupLocation=WindowStartupLocation.CenterOwner,Resources=Resources,
            Content=content is SceneEditor or OfflineHelp or TaskCenter or Comparison ? new Border{Child=content,Padding=new(19)}:
                new ScrollViewer {Content=content,Padding=new(19),VerticalScrollBarVisibility=ScrollBarVisibility.Auto}};
        if(content is SceneEditor editor)
            dialog.Closing+=(_,e)=>{
                if((ShowActivated || Model.Local && Model.Desk!=null) && !editor.ConfirmClose(dialog))e.Cancel=true;
            };
        Panel=dialog;
        dialog.Closed+=(_,_)=>{
            if(Panel!=dialog)return;
            Panel=null;
            Dispatcher.InvokeAsync(()=>{
                if(!IsLoaded || Panel!=null || initiator is not {IsVisible:true,IsEnabled:true,Focusable:true})return;
                System.Windows.Input.FocusManager.SetFocusedElement(this,initiator);
                if(ShowActivated && IsActive)initiator.Focus();
            },System.Windows.Threading.DispatcherPriority.Loaded);
        };
        dialog.PreviewKeyDown+=(_,e)=>{if(e.Key==System.Windows.Input.Key.Escape)dialog.Close();};
        if (!ShowActivated)
        {
            dialog.WindowStartupLocation=WindowStartupLocation.Manual;
            dialog.Top=dialog.Left=-16000;
            dialog.ShowActivated=false;
        }
        dialog.Show();
        return dialog;
    }
    static Button ActionButton(string title,RoutedEventHandler click)
    {
        var b=new Button{Content=title}; b.Click+=click; return b;
    }
    void Filters(object sender,RoutedEventArgs e)
    {
        var form=new StackPanel();
        form.Children.Add(Text(TextOf("条件筛选"),20));
        var description=new CheckBox{Content=TextOf("示例描述模式 · 支持主体、米制高度和排除部件"),IsChecked=Model.Filter.Description};
        var whole=new CheckBox{Content=TextOf("排除独立部件"),IsChecked=Model.Filter.ExcludeParts,
            ToolTip=TextOf("仅保留已确认的整件和成组物件。完整性待核对的物件暂不显示。")};
        var kinds=Workspace.Kinds(Model.Local && Model.ProjectView && Model.Filter.Collection==null);
        var kind=new ComboBox{Style=(Style)FindResource("SearchChoice"),Padding=new Thickness(8,6,8,6),ItemsSource=kinds.Select(k=>k.Length==0?TextOf("全部类型"):Tile.TypeName(k)).ToArray(),
            SelectedIndex=Math.Max(0,Array.IndexOf(kinds,Model.Filter.Kind)),Margin=new Thickness(4,4,4,9),MinHeight=32};
        System.Windows.Automation.AutomationProperties.SetName(kind,TextOf("资产类型"));
        var height=new TextBox{Text=Model.Filter.MaxHeightMm?.ToString()??""};
        var exact=new CheckBox{Content=TextOf("严格低于上限，排除相等值"),IsChecked=Model.Filter.HeightExclusive};
        if(Model.Demo)form.Children.Add(description);
        else form.Children.Add(Text(Model.UseSemantic?TextOf("按描述搜索。这里的类型和尺寸是必须满足的条件。"):TextOf("名称与相对路径匹配原文。请在这里明确指定类型和尺寸。"),13));
        form.Children.Add(Text(TextOf("资产类型")));form.Children.Add(kind);form.Children.Add(whole);
        System.Windows.Automation.AutomationProperties.SetName(height,TextOf("最大高度（毫米）"));
        form.Children.Add(Text(TextOf("最大高度（毫米），留空表示不限")));form.Children.Add(height);form.Children.Add(exact);
        var original=Model.Filter;
        var omitted=original.ExcludeIds??[];
        var keep=new CheckBox{Content=Phrase($"继续排除已指定的 {omitted.Length} 件"),IsChecked=true,ToolTip=TextOf("取消勾选并应用，可恢复这些物件。")};
        var selected=Model.Selected.ToArray();
        var omit=new CheckBox{Content=Phrase($"排除当前选中的 {selected.Length} 件"),IsEnabled=selected.Length<=512};
        if(Model.Local && omitted.Length>0)form.Children.Add(keep);
        if(Model.Local && selected.Length>0)form.Children.Add(omit);
        var info=Text(Model.Demo?TextOf("示例描述   ")+Workspace.Prompt:
            TextOf("设高度上限会略过高度未知项。排除部件时只保留已确认的整件和成组物件，可在详情中点「更正标注」。"),13);
        form.Children.Add(info);
        var dialog=Sheet(TextOf("拾景 · 筛选"),480,645,form);
        form.Children.Add(ActionButton(TextOf("应用到当前范围"),async (_,_)=>{
            if(!string.IsNullOrWhiteSpace(height.Text) && (!int.TryParse(height.Text,out var h)||h<=0))
            {info.Text=TextOf("高度请填写正整数。");return;}
            var excluded=(keep.IsChecked==true?omitted:[]).Union(omit.IsChecked==true?selected:[]).ToArray();
            if(excluded.Length>512){info.Text=TextOf("每次最多指定 512 件。");return;}
            if(!ReferenceEquals(original,Model.Filter)){info.Text=TextOf("结果已变化，请重新打开筛选。");return;}
            RememberNames(excluded);
            bool draft=Model.HasPicture || Model.KeptModifier!=null;
            var f=original with {ExcludeIds=excluded.Length==0?null:excluded,
                Name=draft?original.Name:Query.Text.Trim(),
                Description=draft?original.Description:Model.Demo?description.IsChecked==true:Model.UseSemantic && Query.Text.Trim().Length>0,
                ExcludeParts=whole.IsChecked==true,Kind=kind.SelectedIndex>0?kinds[kind.SelectedIndex]:null,
                MaxHeightMm=int.TryParse(height.Text,out var mm)?mm:null,HeightExclusive=exact.IsChecked==true && !string.IsNullOrWhiteSpace(height.Text)};
            if(!draft && f.Description && Model.CanSearch)f=f with {Mode=Model.MatchMode,Without=Model.Without};
            dialog.Close();
            await RunAsync(()=>Model.ChangeConditionsAsync(f));
        }));
        form.Children.Add(ActionButton(TextOf("清除筛选"),async (_,_)=>{
            if(!ReferenceEquals(original,Model.Filter)){info.Text=TextOf("结果已变化，请重新打开筛选。");return;}
            dialog.Close();
            var cleared=original.WithoutCondition(ConditionKind.Filters);
            if(!Model.HasPicture && Model.KeptModifier==null && !Model.Demo && original.Name=="" && Query.Text.Trim().Length>0)
                cleared=cleared with { Name=Query.Text.Trim(),Description=Model.UseSemantic,Mode=Model.MatchMode,Without=Model.Without };
            await RunAsync(()=>Model.ChangeConditionsAsync(cleared));
        }));
    }
    async void Correct(object sender,RoutedEventArgs e)
    {
        if(Model.Detail?.Item is {} item)
            await RunAsync(()=>EditNotesAsync([item.AssetId]));
    }
    async void Jobs(object sender,RoutedEventArgs e) => await RunAsync(async () =>
    {
        if(Model.Local)
        {
            await ShowTasksAsync();
            return;
        }
        var state=await Model.JobsAsync();
        var form=new StackPanel();
        form.Children.Add(Text(Phrase($"缩略图任务   {state.Total} 项   ·   {state.Failed} 项失败"),18));
        foreach(var job in state.Jobs)
        {
            var t=await Model.ResolveAsync(job.AssetId);
            if(t==null) continue;
            var result=job.State switch {"succeeded"=>TextOf("完成"),"failed"=>TextOf("图像无效，已保留占位"),_=>job.State};
            form.Children.Add(Text(Phrase($"{t.Asset.Name}     {result}     尝试 {job.Attempts} 次")));
        }
        Sheet(TextOf("拾景 · 本机任务"),520,580,form);
    });
    async void CompareChosen(object sender,RoutedEventArgs e)
    {
        if(Model.Desk is {} d)await RunAsync(()=>CompareAsync(Model.Selected.Count>0?Model.Selected.ToArray():d.Basket));
    }
    async void CompareLights(object sender,RoutedEventArgs e)=>await RunAsync(()=>CompareAsync(Workspace.Lamps));

}
