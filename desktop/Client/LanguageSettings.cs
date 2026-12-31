using System.Globalization;
using System.Text;

namespace SceneTrove.Client;

// This preference stores only one UI language code. No library or search state lives here.
public static class LanguageSettings
{
    static string Parent(string account)=>Path.Combine(account,"SceneTrove","Preferences");
    public static bool Read(string account)
    {
        bool fallback=CultureInfo.CurrentUICulture.TwoLetterISOLanguageName=="en";
        try
        {
            var parent=Parent(account);
            LocalPaths.ValidateLocal(parent);
            var path=Path.Combine(parent,"language");
            if(!File.Exists(path))return fallback;
            using var stream=ComponentPackage.ReadFile(path);
            if(stream.Length!=2)return fallback;
            Span<byte> input=stackalloc byte[2];
            stream.ReadExactly(input);
            return Encoding.ASCII.GetString(input) switch{"zh"=>false,"en"=>true,_=>fallback};
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or ArgumentException){return fallback;}
    }

    public static bool Write(string account,bool english)
    {
        try
        {
            var folder=Parent(account);
            LocalPaths.ValidateLocal(folder);
            Directory.CreateDirectory(folder);
            LocalPaths.ValidateLocal(folder);
            string path=Path.Combine(folder,"language");
            bool exists=Path.Exists(path);
            if(exists)
            {
                using var prior=ComponentPackage.ReadFile(path);
                if(prior.Length!=2)return false;
                Span<byte> code=stackalloc byte[2];
                prior.ReadExactly(code);
                if(Encoding.ASCII.GetString(code) is not ("en" or "zh"))return false;
            }
            var next=Path.Combine(folder,Guid.NewGuid().ToString("N")+".pending");
            using(var stream=new FileStream(next,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            {
                stream.Write(english?"en"u8:"zh"u8);
                stream.Flush(true);
            }
            File.Move(next,path,exists);
            return true;
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or ArgumentException){return false;}
    }
}
