// Windows inbox bootstrap, hosting only the sealed .NET 10 setup UI.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Forms;

[assembly:AssemblyTitle("拾景 · 安装与维护")]
[assembly:AssemblyCompany("拾景")]
[assembly:AssemblyProduct("拾景 Shijing")]

internal static partial class NativeSetup
{
    static string Label(string zh,string en)
    {
        return System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName=="en"?en:zh;
    }
    static void Require(bool ok) { if(!ok) throw new InvalidDataException(); }
    static string Hash(Stream file)
    {
#if SMART_SETUP
        using(var h=new SHA256Cng())return
#else
        using(var h=SHA256.Create())return
#endif
             BitConverter.ToString(h.ComputeHash(file)).Replace("-","").ToLowerInvariant();
    }
    static string FileHash(string path)
    {
        using(var f=File.OpenRead(path))return Hash(f);
    }
    static void Plain(string path)
    {
        Require((File.GetAttributes(path)&FileAttributes.ReparsePoint)==0);
    }
    static void Parents(string path)
    {
        for(var d=new DirectoryInfo(path);d!=null;d=d.Parent)Plain(d.FullName);
    }
    static string Child(string root,string key)
    {
        Require(!String.IsNullOrEmpty(key) && key.IndexOfAny(new[]{'\\',':','\0'})<0);
        foreach(var s in key.Split('/'))
            Require(s.Length!=0 && s!="." && s!=".." && !s.EndsWith(".") && !s.EndsWith(" "));
        var full=Path.GetFullPath(Path.Combine(root,key.Replace('/','\\')));
        Require(full.StartsWith(root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase));
        return full;
    }
    static void Retire(string root,Dictionary<string,string> files,HashSet<string> directories)
    {
        // Never enumerate or recursively remove a user directory. Keep a changed or busy member.
        foreach(var e in files)
        {
            try
            {
                var name=Child(root,e.Key);
                Parents(Path.GetDirectoryName(name));
                Plain(name);
                if(FileHash(name)==e.Value)File.Delete(name);
            }
            catch(IOException){}catch(UnauthorizedAccessException){}
        }
        var order=new List<string>(directories);
        order.Sort((a,b)=>b.Length.CompareTo(a.Length));
        foreach(var folder in order)
        {
            try
            {
                if(folder!=root && !folder.StartsWith(root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))continue;
                Parents(folder);
                Directory.Delete(folder,false);
            }
            catch(IOException){}catch(UnauthorizedAccessException){}
        }
    }

    [STAThread]
    public static int Main(string[] args)
    {
        var checking=args.Length==1 && args[0]=="--self-check";
        if(!checking && args.Length!=0)return 2;
        var verified=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        var directories=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string root=null;
        Form panel=null;
        ProgressBar meter=null;
        try
        {
            if(!checking)
            {
                Application.EnableVisualStyles();
                panel=new Form {Text=Label("拾景 · 正在核验安装包","Shijing · Verifying installer"),Width=434,Height=144,StartPosition=FormStartPosition.CenterScreen,
                    ControlBox=false,MaximizeBox=false,MinimizeBox=false,FormBorderStyle=FormBorderStyle.FixedDialog,
                    AutoScaleMode=AutoScaleMode.Dpi};
                panel.Controls.Add(new Label {Text=Label("正在检查离线程序和桌面运行时，请稍候。","Checking offline files and the desktop runtime…"),Left=22,Top=20,AutoSize=true});
                meter=new ProgressBar {Left=24,Top=57,Width=370,Height=10};
                panel.Controls.Add(meter);panel.Show();panel.Update();
            }
            var tmp=Path.GetFullPath(Path.GetTempPath());
            Parents(tmp);
            var location=Path.Combine(tmp,"SJ-"+Guid.NewGuid().ToString("N"));
            Require(!Directory.Exists(location)&&!File.Exists(location));
            Directory.CreateDirectory(location);
            Parents(location);
            root=location;
            directories.Add(root);
#if SMART_SETUP
            if(new DriveInfo(Path.GetPathRoot(root)).AvailableFreeSpace<4608L*1024*1024)
            {
                if(!checking)MessageBox.Show(Label("临时盘需预留 4.5 GiB 用于离线安装。","Setup needs 4.5 GiB on the temporary drive."),Label("拾景","Shijing"));
                return 1;
            }
#endif
            using(var bytes=Assembly.GetExecutingAssembly().GetManifestResourceStream("image"))
            {
                Require(bytes!=null && Hash(bytes)==Sealed.Archive);
                bytes.Position=0;
                using(var zip=new ZipArchive(bytes,ZipArchiveMode.Read,false,Encoding.UTF8))
                {
                    var list=zip.GetEntry("SHA256SUMS.txt");
                    Require(list!=null && list.Length<1024*1024);
                    using(var stream=list.Open())Require(Hash(stream)==Sealed.Manifest);
                    var planned=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
                    using(var input=new StreamReader(list.Open(),new UTF8Encoding(false,true)))
                    {
                        string line;
                        while((line=input.ReadLine())!=null)
                        {
                            Require(line.Length>66 && line.Substring(64,2)=="  ");
                            planned.Add(line.Substring(66),line.Substring(0,64));
                        }
                    }
                    planned.Add("SHA256SUMS.txt",Sealed.Manifest);
#if SMART_SETUP
                    Require(planned.Count==zip.Entries.Count+2 && planned.Count<=4097);
                    if(meter!=null)meter.Maximum=planned.Count+2000;
#else
                    Require(planned.Count==zip.Entries.Count && planned.Count<=4097);
                    if(meter!=null)meter.Maximum=planned.Count;
#endif
                    long total=0;
                    foreach(var item in zip.Entries)
                    {
                        string expected;
                        Require(planned.TryGetValue(item.FullName,out expected));
                        Require(item.Length<=536870912 && (total=checked(total+item.Length))<=2147483648L);
                        var path=Child(root,item.FullName);
                        var folder=Path.GetDirectoryName(path);
                        Directory.CreateDirectory(folder);
                        Parents(folder);
                        for(var p=new DirectoryInfo(folder);p!=null && p.FullName!=root;p=p.Parent) directories.Add(p.FullName);
                        using(var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                        using(var member=item.Open())member.CopyTo(output);
                        Plain(path);
                        Require(FileHash(path)==expected);
                        verified.Add(item.FullName,expected);
                        if(meter!=null){meter.Value=verified.Count;Application.DoEvents();}
                    }
#if SMART_SETUP
                    ExtractOffline(root,planned,verified,directories,meter);
#endif
                    Require(verified.Count==planned.Count);
                }
            }
            if(panel!=null){panel.Close();panel.Dispose();panel=null;}
            var program=Child(root,"Try/Shijing.Wpf.exe");
            var target=new ProcessStartInfo(program,(checking?"--check-installer ":"--maintain-image ")+Sealed.Manifest);
            target.WorkingDirectory=Path.GetDirectoryName(program);
            target.CreateNoWindow=true;target.UseShellExecute=false;
            using(var app=Process.Start(target))
            {
                app.WaitForExit();
                Require(app.ExitCode==0);
            }
            return 0;
        }
        catch(Exception)
        {
            if(!checking)MessageBox.Show(Label("安装内容未通过核验或无法启动。请核对安装包与临时目录的可用空间。","Setup could not verify or start the app. Check the installer and free space for temporary files."),Label("拾景","Shijing"));
            return 1;
        }
        finally { if(panel!=null)panel.Dispose();if(root!=null)Retire(root,verified,directories); }
    }
}
