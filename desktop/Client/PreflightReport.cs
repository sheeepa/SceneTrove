using System.Text;
using Shijing.Contracts;

namespace Shijing.Client;

public sealed partial class CoreHost : IInspectionReports
{
    public bool ReportsAvailable=>mode=="local" && Running && choice!=null;

    public string SavePreflight(string descriptor,string redactedText)
    {
        if(!ReportsAvailable || string.IsNullOrWhiteSpace(redactedText) ||
            Encoding.UTF8.GetByteCount(redactedText)>2*1024*1024)throw new InvalidDataException();
        LocalPaths.ValidateLocal(directory);
        LocalPaths.ValidateLocal(descriptor);
        var project=Path.GetDirectoryName(descriptor)??throw new InvalidDataException();
        if(!Path.GetExtension(descriptor).Equals(".uproject",StringComparison.OrdinalIgnoreCase) ||
           !Path.GetFileName(directory).Equals("LibraryData",StringComparison.OrdinalIgnoreCase) ||
           Nested(directory,project) || Nested(project,directory))throw new InvalidDataException();

        return SaveLibraryReport("PreflightReports",redactedText);
    }
    string SaveLibraryReport(string category,string redactedText)
    {
        if(!ReportsAvailable || string.IsNullOrWhiteSpace(redactedText) || Encoding.UTF8.GetByteCount(redactedText)>2*1024*1024 ||
           !Path.GetFileName(directory).Equals("LibraryData",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException();
        LocalPaths.ValidateLocal(directory);
        var folder=Path.Combine(directory,category);
        // The user cannot supply the output folder or filename. This produces a personal text file,
        // separate from the catalog, receipts, application files, asset roots and selected target.
        LocalPaths.ValidateLocal(folder);
        using var identity=Owned("NativeLibrary.id");
        using var marker=Owned(LibraryHomes.Stamp);
        Directory.CreateDirectory(folder);
        LocalPaths.ValidateLocal(folder);
        var target=Path.Combine(folder,"Shijing-"+DateTime.Now.ToString("yyyyMMdd-HHmmss",
            System.Globalization.CultureInfo.InvariantCulture)+"-"+Guid.NewGuid().ToString("N")[..8]+".txt");
        var pending=target+".pending";
        using(var file=new FileStream(pending,FileMode.CreateNew,FileAccess.Write,FileShare.None))
        {
            file.Write(Encoding.UTF8.GetBytes(redactedText));
            file.Flush(true);
        }
        LocalPaths.ValidateLocal(folder);
        File.Move(pending,target,false);
        return target;
    }

    static bool Nested(string child,string parent)
    {
        var path=Path.GetRelativePath(parent,child);
        return !Path.IsPathFullyQualified(path) && path!=".." &&
            !path.StartsWith(".."+Path.DirectorySeparatorChar,StringComparison.Ordinal);
    }

    FileStream Owned(string name)
    {
        var input=ComponentPackage.ReadFile(Path.Combine(directory,name));
        try
        {
            if(input.Length!=32)throw new InvalidDataException();
            Span<byte> data=stackalloc byte[32];
            input.ReadExactly(data);
            if(Encoding.ASCII.GetString(data)!=profile)throw new InvalidDataException();
            return input;
        }
        catch {input.Dispose();throw;}
    }
}
