using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Media;
using Shijing.Contracts;
using Shijing.Presentation;

namespace Shijing.Wpf;

public partial class MainWindow
{
    async void SourceCreditsClick(object sender,RoutedEventArgs e)=>await RunAsync(ShowCreditsAsync);

    public async Task ShowCreditsAsync()
    {
        if(Model.Detail?.Item is not {} item || !Model.CanRegister)return;
        var sheet=await Model.ReadRightsAsync(item);
        if(!IsLoaded || Model.Detail?.Item.AssetId!=item.AssetId || Model.Detail.Item.Rev!=item.Rev)return;
        var form=new StackPanel();
        var window=Sheet(TextOf("来源与许可"),720,660,form);
        form.Children.Add(Text(item.Name,19));
        var policy=Text(TextOf("文件登记优先。整包设置只覆盖当前核过的成员。用途逐项填写，未知时请留为未知。"),13);
        policy.Foreground=(Brush)FindResource("Subtle");
        form.Children.Add(policy);
        var feedback=Text(sheet.Conflict?TextOf("文件与整包许可冲突，请核对凭证。"):
            sheet.Outdated?TextOf("已有记录与当前文件不符，请重新核对。"):TextOf("仅保存在本机，不会自动启用这些用途。"),13);
        feedback.Foreground=(Brush)FindResource("Accent");
        form.Children.Add(feedback);
        var scope=new ComboBox{Name="CreditsScope",Style=(Style)FindResource("SearchChoice"),MinHeight=32,Margin=new Thickness(4),
            ItemsSource=new[]{TextOf("仅此文件"),TextOf("当前资产包")+"  ·  "+sheet.Members},SelectedIndex=0};
        AutomationProperties.SetName(scope,TextOf("登记范围"));
        form.Children.Add(scope);
        var holder=new Grid();
        form.Children.Add(holder);
        var blank=new SourceCredits("","","","","","","?????");
        var options=new List<StackPanel>();
        var inputs=new List<Func<SourceCredits>>();
        foreach(var source in new[]{sheet.File,sheet.Pack})
        {
            var parent=new StackPanel{Visibility=Visibility.Collapsed};
            holder.Children.Add(parent);
            options.Add(parent);
            var value=source??blank;
            var grid=new Grid();
            parent.Children.Add(grid);
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            for(int i=0;i<3;i++)grid.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
            int n=0;
            TextBox Field(string name,string label,string prior)
            {
                var box=new StackPanel{Margin=new Thickness(0,0,6,1)};
                var text=new TextBox{Text=prior,Name=name,Margin=new Thickness(4,0,3,0),MaxLength=512,MinHeight=30};
                AutomationProperties.SetName(text,label);
                box.Children.Add(Text(label,12));
                box.Children.Add(text);
                Grid.SetColumn(box,n%2);Grid.SetRow(box,n/2);n++;
                grid.Children.Add(box);
                return text;
            }
            var creator=Field("Author",TextOf("创作者或机构"),value.Creator);
            var site=Field("OriginSite",TextOf("来源网址（不含参数或凭据）"),value.Site);
            var received=Field("Acquired",TextOf("取得方式"),value.Received);
            var license=Field("LicenseNote",TextOf("许可名称与版本"),value.License);
            var proof=Field("Proof",TextOf("凭证编号或本机位置"),value.Proof);
            var reviewer=Field("Reviewer",TextOf("核实人"),value.Reviewer);
            var choices=new Grid();
            var pickers=new List<ComboBox>();
            foreach(var purpose in Workspace.Purposes)
            {
                var index=pickers.Count;
                choices.ColumnDefinitions.Add(new ColumnDefinition());
                var box=new StackPanel();
                Grid.SetColumn(box,index);
                var picker=new ComboBox{Style=(Style)FindResource("SearchChoice"),MinHeight=32,
                    Name="Use"+index,ItemsSource=Workspace.Decisions,SelectedIndex=Math.Max(0,"?+-".IndexOf(value.Uses[index])),Margin=new Thickness(3)};
                AutomationProperties.SetName(picker,purpose);
                box.Children.Add(Text(purpose,12));box.Children.Add(picker);
                choices.Children.Add(box);pickers.Add(picker);
            }
            parent.Children.Add(choices);
            var prior=source==null?TextOf("未登记"):
                TextOf("核实时间")+"  "+(long.TryParse(value.Reviewed,out long sec)?DateTimeOffset.FromUnixTimeSeconds(sec).ToLocalTime().ToString("g"):"—");
            if(source==null && options.Count==1 && sheet.Pack!=null)prior=TextOf("沿用整包登记。切换范围查看原始依据。");
            parent.Children.Add(Text(prior,12));
            inputs.Add(()=>new(creator.Text.Trim(),site.Text.Trim(),received.Text.Trim(),license.Text.Trim(),proof.Text.Trim(),
                reviewer.Text.Trim(),string.Concat(pickers.Select(p=>"?+-"[Math.Max(0,p.SelectedIndex)]))));
        }
        var footer=new WrapPanel{Margin=new Thickness(0,9,0,0)};
        form.Children.Add(footer);
        var save=new Button{Name="SaveCredits",Content=TextOf("保存登记"),Style=(Style)FindResource("Primary")};
        var clear=new Button{Name="WithdrawCredits",Content=TextOf("撤销此登记")};
        var cancel=new Button{Content=TextOf("取消")};
        foreach(var b in new[]{save,clear,cancel})footer.Children.Add(b);
        bool withdrawing=false;
        void Refresh()
        {
            for(int k=0;k<2;k++)options[k].Visibility=Visible(k==scope.SelectedIndex);
            clear.Visibility=Visible((scope.SelectedIndex==1?sheet.Pack:sheet.File)!=null);
            withdrawing=false;clear.Content=TextOf("撤销此登记");
        }
        Refresh();
        scope.SelectionChanged+=(_,_)=>Refresh();
        async Task Apply(bool remove)
        {
            var i=scope.SelectedIndex;
            if(!window.IsLoaded || i<0 || !footer.IsEnabled)return;
            if(remove && !withdrawing)
            {
                withdrawing=true;
                clear.Content=TextOf("确认撤销登记");return;
            }
            footer.IsEnabled=false;
            try
            {
                await Model.RecordAsync(sheet,i==1,remove?null:inputs[i]());
                window.Close();
            }
            catch(CoreError error){feedback.Text=error.Message;}
            catch(OperationCanceledException){window.Close();}
            catch(Exception){feedback.Text=TextOf("保存失败，请重新核对资料。");}
            finally{footer.IsEnabled=true;}
        }
        save.Click+=async(_,_)=>await Apply(false);
        clear.Click+=async(_,_)=>await Apply(true);
        cancel.Click+=(_,_)=>window.Close();
    }
}
