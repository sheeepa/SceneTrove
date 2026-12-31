namespace SceneTrove.Modules.Models.Contracts;

public sealed record ComponentState(string Role, string State, bool Enabled, long Bytes);
public sealed record ModelSpace(string Id, string Name, string Revision, string Source, string License,
    string Signature, string CaptionSignature, string? PriorSignature = null)
{
    // Only the verified adapter can declare its previous, query-only compatibility space.
    public bool Prior => Signature == PriorSignature;
    public ModelSpace? Reader(string space) => Signature == space ? this :
        PriorSignature == space ? this with { Signature = space } : null;
}
public sealed record ModelInventory(ComponentState[] Components, ModelSpace[] Profiles, string Revision);
public sealed record ImportOffer(string Ticket, string Role, string Name, string Revision, string Source,
    string License, long Bytes);
public sealed record Analysis(string Subject, string Part, string Colors, string Materials,
    string Wear, string Structure, string Style);
public enum EncodingRole { Query, Documents, Pictures, Combined }

// Session-only resource policy. The identity of any editor stays inside the local adapter.
public interface IForegroundAccess
{
    bool EditorAllowed {get;}
    Action ReviewEditor(bool allow);
}

public interface IModelRuntime : IAsyncDisposable
{
    string LibraryId { get; }
    ModelInventory Inventory();
    Task<ImportOffer> InspectAsync(string file, CancellationToken ct);
    Task InstallAsync(string ticket, Action<string,long,long> report, CancellationToken ct);
    Task SetEnabledAsync(string role, bool enabled, Action<string,long,long> report, CancellationToken ct);
    Task PrepareAsync(ModelSpace profile, bool captions, bool background, CancellationToken ct);
    Task<float[][]> EncodeAsync(ModelSpace profile, EncodingRole role, string[] texts,
        byte[][] images, bool background, CancellationToken ct, string?[]? titles = null);
    Task<Analysis> DescribeAsync(ModelSpace profile, byte[] png, CancellationToken ct);
    void Unload();
}

public interface IModelService : IModelRuntime
{
    ModelSpace Resolve(string profileId, bool captions);
}
