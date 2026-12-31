namespace SceneTrove.Contracts;

public enum PackStatus { Missing, Disabled, Registered, Damaged }
public enum PackAction { Install, Verify, Disable, Enable, Copy }
public sealed record LocalPack(string Role,string Archive,long Bytes,int Files,PackStatus Status,bool DependenciesReady);
public sealed record ComponentUpdate(string Role,PackAction Action,string? Source=null);
public sealed record ComponentProgress(string Phase,long Done,long Total);

public interface IComponents
{
    LocalPack[] ListPacks();
    Task UpdatePackAsync(ComponentUpdate action,IProgress<ComponentProgress> progress,CancellationToken token);
}

public sealed record PackFile(string Role,string Path,long Bytes,bool Installed=false);
public interface IPackFiles
{
    PackFile? FindLocal(string role);
    PackFile Identify(string path);
    PackFile Previous(string role,string library);
}
