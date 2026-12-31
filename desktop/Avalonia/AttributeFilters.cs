using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using SceneTrove.Contracts;
using SceneTrove.Presentation;
using static SceneTrove.Presentation.AttributeLabels;

namespace SceneTrove.Studio;

public sealed partial class StudioWindow
{
    static readonly Dictionary<string,string> ColorsByName=new()
    {
        ["black"]="#19191C",["white"]="#F0EFE8",["gray"]="#929597",["red"]="#D84838",
        ["brown"]="#9E5D32",["orange"]="#EF8A29",["yellow"]="#F0CE49",["green"]="#45AC70",
        ["cyan"]="#39B6BA",["blue"]="#4487DB",["purple"]="#995AC6",["pink"]="#D977AC"
    };

    internal static string[] ColorFamilies=>ColorsByName.Keys.ToArray();

    async Task ChooseAttributesAsync()
    {
        var gallery=Model.Gallery;
        if(gallery.AtPacks)
        {
            Model.Inform(Label("OpenPack"));
            return;
        }
        var fields=await Model.Desk.AttributeChoicesAsync(gallery.Kind is >0 and <5?Workspace.Kinds(false)[gallery.Kind]:null,
            gallery.Mode==0?gallery.Query.Trim():"",gallery.NoParts);
        var panel=Dialogs.Stack(Dialogs.Text(Label("Hint"),true));
        string Axis(string title,AttributeRange axis)=>title+"   "+(axis.Min is {} low?
            $"{low:N0} – {axis.Max:N0} mm":Label("NoMeasurement"))+
            "  ·  "+Label("Unknown",axis.Unknown);
        foreach(var (title,range) in new[]{(Label("Width"),fields.Width),(Label("Depth"),fields.Depth),
            (Label("Height"),fields.Height)}) panel.Children.Add(Dialogs.Text(Axis(title,range)));
        string? color=gallery.ColorFamily,format=gallery.Format;
        var buttons=new List<(Button Button,string? Value)>();
        void Mark()
        {
            foreach(var pair in buttons)
            {
                bool selected=pair.Value==color;
                pair.Button.Classes.Set("primary",selected);
                pair.Button.BorderThickness=new Thickness(selected?2:1);
            }
        }
        panel.Children.Add(Dialogs.Text(Label("Colors",fields.UnknownColor)));
        var chips=new WrapPanel();
        void Add(string? value,string label,string? hex=null)
        {
            var button=Dialogs.Button(label,()=>{color=value;Mark();});
            button.Name="Swatch"+(value??"Any");
            if(hex!=null)
            {
                var tile=new Border {Width=14,Height=14,CornerRadius=new CornerRadius(7),Background=Brush.Parse(hex)};
                button.Content=Dialogs.Line(tile,Dialogs.Text(label));
            }
            button.Margin=new Thickness(0,0,8,6);
            chips.Children.Add(button);
            buttons.Add((button,value));
        }
        Add(null,Label("ColorsAll"));
        foreach(var (id,n) in fields.Colors)
            if(ColorsByName.TryGetValue(id,out var value)) Add(id,Label(id)+"   "+n,value);
        Mark();
        panel.Children.Add(chips);
        panel.Children.Add(Dialogs.Text(Label("ColorsHelp"),true));
        panel.Children.Add(Dialogs.Text(Label("Formats",fields.UnknownFormat)));
        var formats=fields.Formats.Keys.ToList();
        var menu=new ComboBox {Name="FileFormatFilter",ItemsSource=new[]{Label("FormatsAll")}
            .Concat(formats.Select(key=>key+"   ·   "+fields.Formats[key])).ToArray(),
            SelectedIndex=format==null?0:formats.IndexOf(format)+1};
        if (format!=null && !formats.Contains(format))
        {
            menu.SelectedIndex=-1;
            menu.PlaceholderText=Label("Unavailable",format);
        }
        panel.Children.Add(menu);
        var warning=Dialogs.Text("");
        warning.Foreground=Brush.Parse("#FFBE79");
        panel.Children.Add(warning);
        if(color!=null && !fields.Colors.ContainsKey(color)) warning.Text=Label("ColorChanged");
        if(!await Dialogs.ShowAsync(this,Model.L.Appearance,panel,Model.L.Apply,610,565,
            ()=>menu.SelectedIndex>=0 && (color==null || fields.Colors.ContainsKey(color)))) return;
        gallery.Format=menu.SelectedIndex==0?null:formats[menu.SelectedIndex-1];
        gallery.ColorFamily=color;
        await Model.SearchAsync();
    }
}
