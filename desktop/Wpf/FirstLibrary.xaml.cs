using Microsoft.Win32;
using System.Windows;
using Shijing.Presentation;

namespace Shijing.Wpf;

public partial class FirstLibrary:Window
{
    readonly LibraryStart model;
    public bool Accepted {get;private set;}
    public FirstLibrary(LibraryStart model)
    {
        this.model=model;
        InitializeComponent();
        Width=Math.Min(Width,SystemParameters.WorkArea.Width);
        Height=Math.Min(Height,SystemParameters.WorkArea.Height);
        Render();
    }
    void LanguageClick(object sender,RoutedEventArgs e)
    {
        bool saved=LanguageSession.Switch();
        model.Relabel();
        Render();
        if(!saved)Feedback.Text=IsEnglish?"Language changed for this session only.":"本次会话已切换语言，未能保存偏好。";
    }
    void Render()
    {
        SwitchLanguage.Content=LanguageSession.Target;
        var choice=model.Choice;
        bool existing=choice?.ExistingId!=null;
        Proceed.Content=existing?TextOf("打开资料库"):TextOf("创建并打开");
        Proceed.IsEnabled=choice!=null;
        ChoiceLabel.Text=existing?TextOf("已有资料库"):TextOf("新建资料库");
        Location.Text=choice?.Folder??"";
        Free.Text=choice==null?"":Phrase($"磁盘可用空间    {choice.FreeBytes/1073741824d:N1} GiB");
        if(choice!=null && model.Choice?.ExistingId==null)
            Free.Text+=TextOf("    ·    智能检索需 1.91 GiB，建库另留 80 GiB");
        Feedback.Text=choice==null?model.Message:existing?TextOf("将核对资料身份，原位置保持不变。"):TextOf("确认后才会创建 LibraryData 文件夹。");
    }
    public void ChoosePath(string path,bool existing)
    {
        model.Select(path,existing);
        Render();
    }
    void Pick(bool existing)
    {
        var picker=new OpenFolderDialog{Title=existing?TextOf("选择本版的 LibraryData 文件夹"):TextOf("选择新建资料库的上级目录"),
                                       Multiselect=false,AddToRecent=false};
        if(picker.ShowDialog(this)==true)ChoosePath(picker.FolderName,existing);
    }
    void Existing(object sender,RoutedEventArgs e)=>Pick(true);
    void NewLocation(object sender,RoutedEventArgs e)=>Pick(false);
    void Quit(object sender,RoutedEventArgs e)=>Close();
    void Start(object sender,RoutedEventArgs e)
    {
        if(model.Choice==null)return;
        Accepted=true;
        Close();
    }
}
