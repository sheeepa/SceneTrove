using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Shijing.Wpf;

// Read text compiled into this program only. No external markup, network links or shell commands.
public partial class OfflineHelp : UserControl
{
    sealed record Chapter(string Title,string[] Lines);
    readonly List<Chapter> pages=[];

    public OfflineHelp(string version)
    {
        InitializeComponent();
        Build.Text=TextOf("本地候选，未签名")+"     ·     "+version+"     ·     Windows x64";
        Add("GUIDE",5);
        Add("PRIVACY",2);
        Add("CHANGES",2);
        Add("NOTICES",2);
        Chapters.ItemsSource=pages.Select(p=>p.Title).ToArray();
        Chapters.SelectedIndex=0;
    }

    void Add(string resource,int count)
    {
        using var file=typeof(OfflineHelp).Assembly.GetManifestResourceStream("Shijing."+resource+".md")
            ?? throw new InvalidDataException();
        using var reader=new StreamReader(file);
        var sections=reader.ReadToEnd().ReplaceLineEndings("\n").Split("\n## ").Skip(1).ToArray();
        if(sections.Length!=count*2)throw new InvalidDataException();
        foreach(string section in sections.Skip(IsEnglish?count:0).Take(count))
        {
            var lines=section.Split('\n',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
            if(lines.Length<2)throw new InvalidDataException();
            pages.Add(new Chapter(lines[0],lines[1..]));
        }
    }
    void Back(object sender,RoutedEventArgs e)=>Chapters.SelectedIndex--;
    void Forward(object sender,RoutedEventArgs e)=>Chapters.SelectedIndex++;
    void Finish(object sender,RoutedEventArgs e)=>Window.GetWindow(this)?.Close();
    void Select(object sender,SelectionChangedEventArgs e)
    {
        var index=Chapters.SelectedIndex;
        if(index<0)return;
        Previous.IsEnabled=index>0;
        Next.IsEnabled=index+1<pages.Count;
        Number.Text=$"{index+1:00}   /   {pages.Count:00}";
        Paragraphs.Children.Clear();
        foreach(var line in pages[index].Lines)
        {
            int n=line.StartsWith("- ",StringComparison.Ordinal)?2:
                line.Length>3 && char.IsAsciiDigit(line[0]) && line[1..3]==". "?3:0;
            var row=new DockPanel {Margin=new Thickness(0,6,0,9)};
            if(n!=0)
                row.Children.Add(new TextBlock {Text=n==2?"•":line[..1],Width=27,FontWeight=FontWeights.SemiBold,
                    VerticalAlignment=VerticalAlignment.Top,LineHeight=24,Foreground=(Brush)FindResource("Accent")});
            row.Children.Add(new TextBlock {Text=line[n..],FontSize=15,LineHeight=24,TextWrapping=TextWrapping.Wrap});
            Paragraphs.Children.Add(row);
        }
        Reader.ScrollToHome();
    }
}
