namespace SceneTrove.Contracts;
public enum InstallationTask { New, CopyLibrary, RestoreBackup, Remove }
public sealed record InstallationRequest(InstallationTask Task,string Parent,string? Source);
public sealed record InstallationResult(string ProgramDirectory,int Verified,bool Removed,bool PreferencesSkipped=false);
public enum MenuOutcome { Unchanged, Added, Retired, CheckManually }
public interface IStartMenu
{
    MenuOutcome Apply(InstallationResult result,string version);
}
public interface IInstallation
{
    string Version {get;}
    Task<InstallationResult> ApplyAsync(InstallationRequest request);
}
