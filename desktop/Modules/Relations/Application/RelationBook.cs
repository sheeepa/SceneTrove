using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using SceneTrove.Kernel;
using SceneTrove.Modules.Relations.Contracts;
using SceneTrove.Modules.Relations.Domain;

namespace SceneTrove.Modules.Relations.Application;

internal sealed record LinkDecision(string Operation, long Expected, AssetReference Root, AssetReference Peer, string Action);

internal sealed record RelationBook(int Schema, LinkDecision[] Decisions, RepairBatch[] Copies)
{
    private const int MaxDocument = 8 << 20;
    private static readonly JsonSerializerOptions Options = new()
    {
        RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true,
        MaxDepth = 16, AllowDuplicateProperties = false, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    public static RelationBook Read(RelationSnapshot snapshot)
    {
        if (string.IsNullOrEmpty(snapshot.Decisions))
            return snapshot.Version == 0 ? new(1, [], []) : throw new ReadFailure("invalid_record");
        if (Encoding.UTF8.GetByteCount(snapshot.Decisions) > MaxDocument) throw new ReadFailure("over_budget");
        try
        {
            var book = JsonSerializer.Deserialize<RelationBook>(snapshot.Decisions, Options);
            if (book == null || book.Schema != 1 || book.Decisions.Length > 4096 || book.Copies.Length > 256 ||
                book.Decisions.Any(e => e == null || !RelationKeys.Token(e.Operation) || e.Expected < 0 ||
                    e.Root.LibraryId != snapshot.Stamp.LibraryId || e.Peer.LibraryId != snapshot.Stamp.LibraryId ||
                    e.Root.AssetId == e.Peer.AssetId) ||
                book.Copies.Any(c => c == null || !Valid(c, snapshot.Stamp.LibraryId)) ||
                book.Decisions.Select(d => d.Operation).Concat(book.Copies.Select(c => c.Operation)).Distinct().Count() !=
                    book.Decisions.Length + book.Copies.Length)
                throw new ReadFailure("invalid_record");
            return book;
        }
        catch (JsonException) { throw new ReadFailure("invalid_record"); }
    }

    public string Serialize()
    {
        var value = JsonSerializer.Serialize(this, Options);
        // Reserve enough room for proof data before making any new staging directory.
        int reserve = Copies.Count(c => c.Phase == "staging") * 512;
        if (Decisions.Length > 4096 || Copies.Length > 256 || Encoding.UTF8.GetByteCount(value) > MaxDocument - reserve)
            throw new ReadFailure("over_budget");
        return value;
    }

    private static bool Valid(RepairBatch batch, string library)
    {
        if (!RelationKeys.Token(batch.Operation) || batch.Root.LibraryId != library || string.IsNullOrEmpty(batch.ScopeEpoch) ||
            batch.Files.Length is < 1 or > RelationKeys.MaxChoices || batch.Files.Any(f => f == null ||
                f.Source.LibraryId != library || !RelationKeys.Safe(f.Key) || f.Bytes is <= 0 or > RelationKeys.MaxFile ||
                !RelationKeys.Digest(f.Sha256)) || batch.Files[0].Source != batch.Root ||
            batch.Files.Sum(f => f.Bytes) > RelationKeys.MaxBytes ||
            batch.Files.DistinctBy(f => f.Key.Normalize(), StringComparer.OrdinalIgnoreCase).Count() != batch.Files.Length)
            return false;
        if (batch.Phase == "staging") return batch.Proof == null;
        return batch.Phase is "publishing" or "published" or "holding" or "held" or "restoring" &&
            batch.Proof is { } proof && RelationKeys.Digest(proof.Manifest) &&
            proof.Area.Length is > 0 and <= 128 && proof.Directory.Length is > 0 and <= 128;
    }

    public string Transition(RepairBatch next, string library)
    {
        if (!Valid(next, library) || Decisions.Any(d => d.Operation == next.Operation))
            throw new ReadFailure("invalid_record");
        var before = Copies.SingleOrDefault(c => c.Operation == next.Operation);
        if (before == null && next.Phase == "staging")
            return (this with { Copies = [.. Copies, next] }).Serialize();
        if (before == null || before.Root != next.Root || before.ScopeEpoch != next.ScopeEpoch || !before.Files.SequenceEqual(next.Files) ||
            before.Proof != null && before.Proof != next.Proof || (before.Phase, next.Phase) is not
            (("staging", "publishing") or ("publishing", "published") or ("published", "holding") or
             ("holding", "held") or ("holding", "published") or ("held", "restoring") or ("restoring", "held") or ("restoring", "published")))
            throw new ReadFailure("operation_mismatch");
        return (this with { Copies = Copies.Select(c => c == before ? next : c).ToArray() }).Serialize();
    }
}
