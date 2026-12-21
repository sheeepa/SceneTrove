global using static Shijing.Presentation.InterfaceText;
using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Markup;

namespace Shijing.Wpf;

// Only program-owned XAML strings use this extension. Data bindings never pass through it.
[MarkupExtensionReturnType(typeof(string))]
public sealed class WordExtension(string chinese):MarkupExtension
{
    sealed class LabelValue(string key):INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler? PropertyChanged;
        public string Value=>TextOf(key);
        public void Refresh()=>PropertyChanged?.Invoke(this,new(nameof(Value)));
    }
    static readonly Dictionary<string,LabelValue> Labels=new(StringComparer.Ordinal);

    public override object ProvideValue(IServiceProvider services)
    {
        if(!Labels.TryGetValue(chinese,out var value))Labels.Add(chinese,value=new(chinese));
        return new Binding(nameof(LabelValue.Value)){Source=value,Mode=BindingMode.OneWay}.ProvideValue(services);
    }
    public static void Refresh()
    {
        foreach(var v in Labels.Values.ToArray())v.Refresh();
    }
}

public static class LanguageSession
{
    internal static Func<bool,bool>? Save {get;set;}
    public static void Apply(bool english)
    {
        CultureInfo.DefaultThreadCurrentUICulture=CultureInfo.GetCultureInfo(english?"en-US":"zh-CN");
        WordExtension.Refresh();
    }
    internal static bool Switch()
    {
        Apply(!IsEnglish);
        return Save?.Invoke(IsEnglish)??true;
    }
    public static string Target=>IsEnglish?"中文":"English";
}

public partial class MainWindow
{
    void LanguageClick(object sender,RoutedEventArgs e)
    {
        var windows=Application.Current.Windows.OfType<MainWindow>().ToArray();
        if(windows.Any(w=>w.Panel?.IsVisible==true || w.Model.Scanning || w.Model.Saving))
        {
            Model.Notify(IsEnglish?"Finish the current task and close open panels before switching languages.":
                "请先完成当前任务并关闭已打开的面板，再切换语言。");
            return;
        }
        var saved=LanguageSession.Switch();
        foreach(var w in windows)w.Relabel();
        if(!saved)Model.Notify(IsEnglish?"Language changed for this session only.":"本次会话已切换语言，未能保存偏好。");
    }

    void Relabel()
    {
        LanguageButton.Content=NavLanguage.Content=MenuLanguage.Content=LanguageSession.Target;
        Model.RefreshLanguage();
        RefreshActivity();
        UpdateTools();
        Fit();
        if(Model.Detail!=null)DisplayCaption();
        if(PackRegion.IsVisible)_=RelabelPacksAsync();
    }
    async Task RelabelPacksAsync()
    {
        try{await DisplayPacksAsync(keepText:true);}
        catch(OperationCanceledException){}
        catch(Exception){Model.Notify(TextOf("封面暂不可用，仍可按名称或目录查找。"));}
    }
}
