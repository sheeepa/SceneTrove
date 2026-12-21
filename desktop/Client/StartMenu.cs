using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using Shijing.Contracts;

namespace Shijing.Client;

// Restricted to the current user's Programs folder (a private sibling in setup tests).
// Use the shell link object directly. No .cmd, external script or system-wide registry entry.
public sealed class StartMenu(string programs,string applicationName):IStartMenu
{
    [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellLink
    {
        void GetPath(IntPtr path,int length,IntPtr findData,int flags);
        void GetIDList(out IntPtr item);
        void SetIDList(IntPtr item);
        void GetDescription(IntPtr path,int length);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)]string description);
        void GetWorkingDirectory(IntPtr path,int length);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)]string directory);
        void GetArguments(IntPtr value,int length);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)]string arguments);
        void GetHotkey(out short value);
        void SetHotkey(short value);
        void GetShowCmd(out int value);
        void SetShowCmd(int value);
        void GetIconLocation(IntPtr path,int length,out int index);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)]string location,int index);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)]string path,int reserved);
        void Resolve(IntPtr window,int flags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)]string path);
    }

    [SupportedOSPlatform("windows")]
    static void Save(string file,string exe)
    {
        var id=new Guid("00021401-0000-0000-C000-000000000046");
        var link=(IShellLink)Activator.CreateInstance(Type.GetTypeFromCLSID(id,true)!)!;
        try
        {
            link.SetPath(exe);
            link.SetWorkingDirectory(Path.GetDirectoryName(exe)!);
            link.SetDescription("拾景 Shijing");
            link.SetIconLocation(exe,0);
            ((IPersistFile)link).Save(file,true);
        }
        finally{Marshal.FinalReleaseComObject(link);}
    }

    static string Receipt(string shortcut,string target)
    {
        using var stream=ComponentPackage.ReadFile(shortcut);
        if(stream.Length is 0 or >65536)throw new InvalidDataException();
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(target+"\n"+
            Convert.ToHexString(SHA256.HashData(stream)))));
    }

    public MenuOutcome Apply(InstallationResult result,string version)
    {
        if(!OperatingSystem.IsWindows() || version is not ("1.0.0-beta.15" or "1.0.0-beta.15.preview"))
            return MenuOutcome.Unchanged;
        var root=result.ProgramDirectory;
        LocalPaths.ValidateLocal(root);
        LocalPaths.ValidateLocal(programs);
        if(!Directory.Exists(programs) || Path.GetFileName(root)!="拾景-"+version)
            return MenuOutcome.CheckManually;
        var link=Path.Combine(programs,"拾景 Shijing "+version+".lnk");
        var marker=Path.Combine(root,"Shijing.menu");
        if(Path.GetFileName(applicationName)!=applicationName || !applicationName.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))
            return MenuOutcome.CheckManually;
        var target=Path.Combine(root,"Try",applicationName);
        if(result.Removed)
        {
            if(!File.Exists(marker) || !File.Exists(link))return MenuOutcome.Unchanged;
            if(!File.Exists(Path.Combine(root,"Shijing.retired")))return MenuOutcome.CheckManually;
            using var saved=ComponentPackage.ReadFile(marker);
            if(saved.Length!=64)return MenuOutcome.CheckManually;
            var raw=new byte[64];
            saved.ReadExactly(raw);
            if(Encoding.ASCII.GetString(raw)!=Receipt(link,target))return MenuOutcome.CheckManually;
            // Preserve the original bytes with the retired application, including on another volume.
            File.Move(link,Path.Combine(root,"Shijing.menu.retained"));
            return MenuOutcome.Retired;
        }
        LocalPaths.ValidateLocal(target);
        if(!File.Exists(target) || !File.Exists(Path.Combine(root,"Shijing.install")) ||
            Path.Exists(link) || Path.Exists(marker))return MenuOutcome.CheckManually;
        var temporary=Path.Combine(root,"Shijing-"+Guid.NewGuid().ToString("N")+".lnk");
        if(Path.Exists(temporary))return MenuOutcome.CheckManually;
        Save(temporary,target);
        var pin=Receipt(temporary,target);
        using(var output=new FileStream(marker,FileMode.CreateNew,FileAccess.Write,FileShare.None))
        {
            output.Write(Encoding.ASCII.GetBytes(pin));
            output.Flush(true);
        }
        File.Move(temporary,link);
        return MenuOutcome.Added;
    }
}
