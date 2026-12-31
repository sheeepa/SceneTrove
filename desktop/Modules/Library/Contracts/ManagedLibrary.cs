using SceneTrove.Kernel;

namespace SceneTrove.Modules.Library.Contracts;

public sealed record LinkedRoot(string Id, string Path, string Identity, string Name, bool Linked, bool Online,
    bool Watch, long Revision, string Phase, long LastCheckedUtc, int Files, int Seen);
public sealed record LibraryEvent(long Sequence, string Topic, string Subject, long Revision);
public sealed record EventSlice(long After, bool Reset, LibraryEvent[] Changes);
public sealed record SourceFile(string Key, string Identity, long Bytes, long Modified, string DirectoryIdentity,
    string Sha256,long Changes=0);

public interface ISourceFiles
{
    string RootIdentity(string directory);
    bool DirectoryMatches(LinkedRoot source, string relative, string identity);
    string LocalFolder(string directory);
    bool Overlaps(string first, string second);
    bool Current(LinkedRoot source);
    IEnumerable<string> Enumerate(LinkedRoot source, CancellationToken ct);
    SourceFile Discover(LinkedRoot source, string key);
    ValueTask<SourceFile> ObserveAsync(LinkedRoot source, string key, SourceFile? prior, CancellationToken ct);
    bool Unchanged(LinkedRoot source, SourceFile file);
    Task<byte[]> ReadAsync(LinkedRoot source, SourceFile file, int maximum, CancellationToken ct);
}

public interface IRootStore
{
    LinkedRoot[] Roots();
    LinkedRoot Link(LinkedRoot root, CatalogStamp stamp, string operation);
    LinkedRoot SetLink(string sourceId, long expected, bool enabled, string operation);
    void Presence(string sourceId, bool online, long revision);
    long Sequence { get; }
    EventSlice Events(long after);
}
