using System.Windows;
using Shijing.Contracts;
using Shijing.Presentation;

namespace Shijing.Wpf;
public partial class SceneEditor
{
    UsageManifest? snapshot;
    void ManifestState()
    {
        UsageButton.Visibility=model.CanRegister?Visibility.Visible:Visibility.Collapsed;
        UsageButton.IsEnabled=!busy && !Dirty && !Stale && current.Revision!="0";
        if(Dirty || Stale || !model.Online)
        {
            UsageBlock.Visibility=Visibility.Collapsed;
            snapshot=null;
        }
    }
    async void UsageClick(object sender,RoutedEventArgs e)=>await Execute(async()=>
    {
        if(Dirty||Stale||!model.CanRegister)return;
        var report=await model.ReadManifestAsync(current);
        if(Dirty||Stale||!IsLoaded)return;
        snapshot=report;
        UsagePreview.Text=Workspace.Redacted(report);
        UsageBlock.Visibility=Visibility.Visible;
        EditorScroll.ScrollToTop();
    });
    async void SaveUsageClick(object sender,RoutedEventArgs e)=>await Execute(async()=>
    {
        if(Dirty||Stale||snapshot==null)return;
        var path=await model.SaveManifestAsync(current,snapshot);
        Feedback.Text=TextOf("已保存脱敏清单")+"  "+path;
    });
}
