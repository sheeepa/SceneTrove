namespace SceneTrove.Contracts;

// A location is a selection, never an instruction to import a foreign database.
public sealed record LibraryChoice(string Folder,string? ExistingId,long FreeBytes);

public interface ILibraryHomes
{
    string DefaultParent { get; }
    LibraryChoice? Current();
    LibraryChoice Suggest(string parent);
    LibraryChoice Reconnect(string folder);
    void Remember(LibraryChoice choice,string connectedId);
}

public sealed record BackupState(int Keep,string? LastDay,string? Warning);

public interface IBackupManagement
{
    BackupState Status();
    Task SetRetentionAsync(int keep,string operation,CancellationToken ct);
    Task<LocalBackup> CreateAtAsync(string parent,string operation,CancellationToken ct);
}

public interface ILibraryStorage
{
    string Folder { get; }
    (long Catalog,long Derived,long Free) Sizes();
}
