using System.Windows;
using System.Windows.Controls;
using Shijing.Contracts;
using Shijing.Presentation;

namespace Shijing.Wpf;

public partial class DownloadChoice:UserControl
{
    sealed record Choice(string Id,string Name);
    public event Action? Changed;
    public DownloadPlan? Plan {get;private set;}
    SmartEdition? service;
    string role="";
    bool loading;
    public DownloadChoice()=>InitializeComponent();

    public void Configure(SmartEdition? model,string name,bool enabled)
    {
        loading=true;
        Plan=null;
        service=model;
        role=name;
        var choices=new List<Choice>();
        if(enabled && model!=null)
        {
            foreach(var item in new[]{new Choice("auto",TextOf("自动换源")),
                new Choice("mainland",TextOf("模型用魔搭")),new Choice("international",TextOf("模型用 Hugging Face"))})
                if(model.Plan(name,item.Id) is {Hosts.Length:>0})choices.Add(item);
            if(choices.Count==2)choices.RemoveAt(0);
            if(choices.Count>0 && role=="Search" && !model.Accepted)
                choices.Add(new("off",TextOf("仅用本机文件")));
        }
        Routes.ItemsSource=choices;
        Routes.SelectedIndex=choices.Count>0?0:-1;
        Visibility=choices.Count>0?Visibility.Visible:Visibility.Collapsed;
        loading=false;
        Refresh();
    }

    void Pick(object sender,SelectionChangedEventArgs e)
    {
        if(loading)return;
        Refresh();
        Changed?.Invoke();
    }

    public void Refresh()
    {
        Plan=Routes.SelectedItem is Choice route && route.Id!="off"?service?.Plan(role,route.Id):null;
        if(Plan is not {} p){Traffic.Text=Disclosure.Text="";return;}
        Traffic.Text=Phrase($"预计下载 {(p.Bytes-p.Stored)/1e9:N2} / {p.Bytes/1e9:N2} GB");
        var disk=p.SameVolume?Phrase($"额外空间峰值约 {p.CacheBytes/1073741824d:N2} GiB"):
            Phrase($"缓存盘需 {p.CacheBytes/1073741824d:N2} GiB，资料盘需 {p.LibraryBytes/1073741824d:N2} GiB");
        if(!p.EnoughSpace)disk=TextOf("可用空间不足。")+" "+disk;
        var direct=p.Hosts.Contains("huggingface.co") || p.Hosts.Contains("modelscope.cn");
        var runtime=p.Hosts.Contains("github.com")?TextOf("运行环境来自 GitHub Releases。"):TextOf("使用本机运行包。");
        if(p.Hosts.Contains("files.pythonhosted.org"))runtime+=TextOf("Intel OpenMP 来自 PyPI。");
        var models=string.Join(" / ",p.Hosts.Where(v=>v is "huggingface.co" or "modelscope.cn"));
        Disclosure.Text=(direct?runtime+TextOf("模型来自 ")+models:
            TextOf("仅从以下站点获取文件，查询和资产保留在本机。")+" "+string.Join(" · ",p.Hosts))+
            "\n"+disk+"  "+TextOf("不支持续传时会重新下载此文件。");
        Disclosure.ToolTip=string.Join("\n",p.Hosts);
    }
    public static string Describe(TransferProgress p)
    {
        var phase=p.Phase switch {
            "checking"=>TextOf("检查已有下载"),
            "switching"=>TextOf("切换下载来源"),
            "assembling"=>TextOf("正在合并并校验"),
            "restart"=>TextOf("来源不支持续传，正在重新下载"),
            _=>TextOf("正在下载")
        };
        return phase+"  "+p.Host+"  "+$"{p.Done/1e9:N2} / {p.Total/1e9:N2} GB";
    }
}
