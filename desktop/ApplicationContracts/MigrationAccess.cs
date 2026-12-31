namespace SceneTrove.ApplicationContracts;

/// <summary>Old roots are listed for a local desktop decision. No root is selected by default.</summary>
public sealed record MigrationRoot(string Id, string Label, string Path, string State, int Assets, bool CanLink);
public sealed record MigrationPlan(string Ticket, string LibraryId, long Bytes, bool Backup, MigrationRoot[] Sources,
    int Assets, int Favorites, int Basket, int Scenes, int Notes, int Presets, int PackRules, int Rights,
    string[] Warnings);
public sealed record MigrationResult(string Folder, string LibraryId, string Receipt, int Linked, int Assets,
    int Favorites, int Basket, int Scenes, int Notes, int Presets, int PackRules, int Rights, string[] Warnings);

public interface ILegacyMigration
{
    Task<MigrationPlan> InspectAsync(string sourceFolder, CancellationToken ct);
    Task<MigrationResult> ImportAsync(string ticket, string parent, string[] approvedSourceIds, CancellationToken ct);
}
