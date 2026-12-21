using System.IO;
using System.Windows;

namespace Shijing.Wpf;

static class PackDrop
{
    public static string? FileName(IDataObject data)
    {
        try
        {
            return data.GetDataPresent(DataFormats.FileDrop,false) &&
                data.GetData(DataFormats.FileDrop,false) is string[] {Length:1} paths &&
                Path.GetExtension(paths[0]).Equals(".sjpack",StringComparison.OrdinalIgnoreCase)?paths[0]:null;
        }
        catch(System.Runtime.InteropServices.COMException){return null;}
    }
    public static void Over(DragEventArgs e,bool allowed)
    {
        e.Effects=allowed && FileName(e.Data)!=null?DragDropEffects.Copy:DragDropEffects.None;
        e.Handled=true;
    }

    public static string Phase(string stage)=>stage switch {
        "archive"=>TextOf("正在核对组件包"),
        "install"=>TextOf("正在安装"),
        _=>TextOf("正在校验")
    };
}
