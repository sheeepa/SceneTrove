using System.Security.Cryptography;
using System.Text.Json;
using SceneTrove.Kernel;
using SceneTrove.Modules.Catalog.Contracts;
using SceneTrove.Modules.Models.Contracts;
using SceneTrove.Modules.Search.Contracts;
namespace SceneTrove.Adapters.Models;

public sealed partial class SqliteVectorStore
{
    VectorGeneration? ReadGeneration(string? id)
    {
        if (id == null) return null;
        using var cmd = Command("""
            SELECT g.scope,g.catalog,g.profile,g.space,g.caption,g.total,count(m.ordinal),count(m.picture)
            FROM generations g LEFT JOIN members m ON m.gen=g.id WHERE g.id=$id GROUP BY g.id
            """, ("$id", id));
        using var row = cmd.ExecuteReader();
        if (!row.Read()) throw new ReadFailure("invalid_index");
        return new(id, new(libraryId, row.GetString(0), row.GetString(1)), row.GetString(2), row.GetString(3),
            NullableString(row, 4), row.GetInt32(5), row.GetInt32(6), row.GetInt32(7));
    }

    public VectorState Inspect()
    {
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            var pointer=publication?.Read()??published;
            if (db == null && !File.Exists(Path.Combine(root, "vectors.sqlite")))
                return new(pointer?.Epoch??"empty",null,null,null);
            Open();
            using var cmd = Command("SELECT epoch,active,previous,pending FROM heads WHERE singleton=1 AND library=$id",
                ("$id", libraryId));
            using var row = cmd.ExecuteReader();
            if (!row.Read()) throw new ReadFailure("invalid_index");
            var epoch = row.GetString(0);
            var active = NullableString(row, 1);
            var previous = NullableString(row, 2);
            var pending = NullableString(row, 3);
            row.Close();
            if(pointer!=null)return ManagedState(pointer,pending);
            return new(epoch, ReadGeneration(active), ReadGeneration(previous), ReadGeneration(pending));
        }
    }

    public VectorGeneration Start(VectorScope scope, ModelSpace profile, bool captions, int eligible)
    {
        if (scope.LibraryId != libraryId || eligible <= 0) throw new ReadFailure("not_available");
        ModelFiles.Space(home, Math.Max(1 << 24, checked(eligible * 32768L)));
        var draft = new VectorGeneration(Guid.NewGuid().ToString("N"), scope, profile.Id, profile.Signature,
            captions ? profile.CaptionSignature : null, eligible, 0, 0);
        Commit(() =>
        {
            // Extend the regenerable index only when staging a new generation.
            // Existing sealed entries and read-only secondary databases retain their original digest.
            if (!HasEvidence())
            {
                using var add = Command("ALTER TABLE members ADD COLUMN evidence TEXT");
                add.ExecuteNonQuery();
            }
            // Never prune a sealed generation from a different encoding recipe.
            RetireUnbound(profile.Signature);
            if (Inspect().Pending is { } saved)
            {
                if (saved with { Id = draft.Id, Documents = 0, Pictures = 0 } == draft)
                {
                    draft = saved;
                    return;
                }
                using var discard = Command("DELETE FROM generations WHERE id=$id AND seal IS NULL", ("$id", saved.Id));
                if (discard.ExecuteNonQuery() != 1) throw new ReadFailure("invalid_index");
            }
            using var create = Command("""
                INSERT INTO generations(id,scope,catalog,profile,space,caption,total)
                VALUES ($id,$scope,$catalog,$profile,$space,$caption,$total);
                UPDATE heads SET pending=$id WHERE singleton=1;
                """, ("$id", draft.Id), ("$scope", scope.Epoch), ("$catalog", scope.Catalog),
                ("$profile", profile.Id), ("$space", profile.Signature), ("$caption", draft.CaptionSpace), ("$total", eligible));
            create.ExecuteNonQuery();
        });
        return draft;
    }

    bool HasEvidence()
    {
        using var cmd = Command("SELECT count(*) FROM pragma_table_info('members') WHERE name='evidence'");
        return Convert.ToInt32(cmd.ExecuteScalar()) == 1;
    }

    static IndexedEvidence DecodeEvidence(string json)
    {
        if (json.Length > 4096) throw new ReadFailure("invalid_index");
        try
        {
            var value = JsonSerializer.Deserialize<IndexedEvidence>(json);
            if (value is not { Angles.Length: <= 3, Primary: null or "source_preview" } || value.Terms?.Length > 320 ||
                value.Angles.Any(a => a == null || a.Orbit is not (0 or 120 or 240) ||
                    a.Key is not {Length:64} || !a.Key.All(char.IsAsciiHexDigit)))
                throw new ReadFailure("invalid_index");
            return value;
        }
        catch (JsonException) { throw new ReadFailure("invalid_index"); }
    }

    static string EntryDigest(string id, int ordinal, VectorEntry row) =>
        ModelFiles.Hash(JsonSerializer.SerializeToUtf8Bytes(new { id, ordinal, row }));

    public void Stage(string id, int ordinal, VectorEntry entry)
    {
        lock (gate)
        {
            Open();
            using var cmd = Command("""
                INSERT INTO members (gen,ordinal,asset,rev,doc,picture,label,subject,digest,evidence)
                SELECT $id,$n,$asset,$rev,$doc,$pic,$label,$subject,$digest,$evidence
                FROM generations g JOIN heads h ON h.pending=g.id
                WHERE g.id=$id AND g.seal IS NULL AND $n<g.total
                  AND ($label IS NULL OR g.caption IS NOT NULL AND $pic IS NOT NULL)
                ON CONFLICT(gen,ordinal) DO UPDATE SET doc=$doc,picture=$pic,label=$label,subject=$subject,digest=$digest,evidence=$evidence
                WHERE members.asset=$asset AND members.rev=$rev
                """, ("$id", id), ("$n", ordinal), ("$asset", entry.AssetId), ("$rev", entry.Revision),
                ("$doc", entry.DocumentKey), ("$pic", entry.ImageKey), ("$label", entry.CaptionKey),
                ("$evidence", entry.Evidence == null ? null : JsonSerializer.Serialize(entry.Evidence)),
                ("$subject", entry.Subject), ("$digest", EntryDigest(id, ordinal, entry)));
            if (cmd.ExecuteNonQuery() != 1) throw new ReadFailure("stale_snapshot");
        }
    }

    public IEnumerable<VectorData> Rows(string id, IReadOnlyDictionary<string,CatalogItem> allowed, CancellationToken ct)
    {
        if (allowed.Count == 0) yield break;
        lock (gate)
        {
            Open();
            if(Inspect().Active?.Id!=id)throw new ReadFailure("stale_snapshot");
            foreach (var row in ReadRows(id, allowed, ct)) yield return row.Data;
        }
    }

    IEnumerable<(VectorData Data, string Digest)> ReadRows(string id, IReadOnlyDictionary<string,CatalogItem>? allowed,
        CancellationToken ct)
    {
        var args = new List<(string Name,object? Value)> { ("$id", id) };
        string restriction = "";
        if (allowed is { Count: <= 512 })
        {
            args.AddRange(allowed.Keys.Select((key, i) => ("$a" + i, (object?)key)));
            restriction = " AND m.asset IN (" + string.Join(',', args.Skip(1).Select(a => a.Name)) + ")";
        }
        else if (allowed != null)
        {
            // Restrict before reading any vectors. Keep the same global ordinal order for larger grants.
            restriction = " AND m.asset IN (SELECT value FROM json_each($allowed))";
            args.Add(("$allowed", JsonSerializer.Serialize(allowed.Keys)));
        }
        var evidence = HasEvidence() ? "m.evidence" : "NULL";
        using var cmd = Command($"""
            SELECT m.ordinal,m.asset,m.rev,m.doc,m.picture,m.label,m.subject,m.digest,
                   d.value,d.digest,p.value,p.digest,c.value,c.digest,{evidence}
            FROM members m JOIN payloads d ON d.key=m.doc
            LEFT JOIN payloads p ON p.key=m.picture LEFT JOIN payloads c ON c.key=m.label
            WHERE m.gen=$id
            """ + restriction + " ORDER BY m.ordinal", args.ToArray());
        using var interrupt = ct.Register(() => SQLitePCL.raw.sqlite3_interrupt(db!.Handle!));
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            ct.ThrowIfCancellationRequested();
            var asset = reader.GetString(1);
            var rev = reader.GetString(2);
            if (allowed != null && (!allowed.TryGetValue(asset, out var current) || current.Revision != rev)) continue;
            var entry = new VectorEntry(asset, rev, reader.GetString(3), NullableString(reader, 4),
                NullableString(reader, 5), reader.GetString(6), reader.IsDBNull(14) ? null : DecodeEvidence(reader.GetString(14)));
            var digest = EntryDigest(id, reader.GetInt32(0), entry);
            if (reader.GetString(7) != digest) throw new ReadFailure("invalid_index");
            var document = ParseVector(CheckedValue(reader, 8, entry.DocumentKey));
            var picture = entry.ImageKey is { } k ? ParseVector(CheckedValue(reader, 10, k)) : null;
            if (entry.CaptionKey is { } label) _ = CheckedValue(reader, 12, label);
            if (allowed == null && entry.Evidence != null)
                foreach (var angle in entry.Evidence.Angles)
                    if (LoadVector(angle.Key) == null) throw new ReadFailure("invalid_index");
            yield return (new(entry, document, picture), digest);
        }
    }

    string Seal(VectorGeneration generation, CancellationToken ct)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(JsonSerializer.SerializeToUtf8Bytes(generation));
        int count = 0;
        foreach (var row in ReadRows(generation.Id, null, ct))
        {
            hash.AppendData(Convert.FromHexString(row.Digest));
            count++;
        }
        if (generation.Documents != generation.Eligible || count != generation.Eligible)
            throw new ReadFailure("incomplete_index");
        return Convert.ToHexString(hash.GetHashAndReset());
    }

    public void Publish(string id, string expectedEpoch, CancellationToken ct)
    {
        if(publication!=null){PublishManaged(id,expectedEpoch,ct);return;}
        Commit(() =>
        {
            var state = Inspect();
            if (state.Epoch != expectedEpoch || state.Pending is not { } draft || draft.Id != id)
                throw new ReadFailure("stale_snapshot");
            using var cmd = Command("""
                UPDATE generations SET seal=$hash WHERE id=$id AND seal IS NULL;
                UPDATE heads SET previous=active, active=pending, pending=NULL, epoch=$epoch WHERE singleton=1;
                DELETE FROM generations WHERE space=$building AND id NOT IN (SELECT active FROM heads)
                  AND id IS NOT (SELECT previous FROM heads);
                DELETE FROM payloads WHERE key NOT IN (SELECT doc FROM members UNION SELECT picture FROM members
                    WHERE picture IS NOT NULL UNION SELECT label FROM members WHERE label IS NOT NULL
                    UNION SELECT json_extract(a.value,'$.Key') FROM members m, json_each(m.evidence,'$.Angles') a);
                """, ("$id", id), ("$hash", Seal(draft, ct)), ("$building",draft.Space), ("$epoch", Guid.NewGuid().ToString("N")));
            cmd.ExecuteNonQuery();
            ct.ThrowIfCancellationRequested();
        });
    }

    public void Rollback(string previous, string expectedEpoch, CancellationToken ct)
    {
        if(publication!=null){RollbackManaged(previous,expectedEpoch,ct);return;}
        Commit(() =>
        {
            var state = Inspect();
            if (state.Epoch != expectedEpoch || state.Previous is not { } old || previous != old.Id)
                throw new ReadFailure("stale_snapshot");
            using var cmd = Command("""
                UPDATE heads SET active=previous, previous=active, epoch=$epoch
                WHERE singleton=1 AND previous=$id AND (SELECT seal FROM generations WHERE id=$id)=$hash
                """, ("$id", previous), ("$hash", Seal(old, ct)), ("$epoch", Guid.NewGuid().ToString("N")));
            if (cmd.ExecuteNonQuery() != 1) throw new ReadFailure("invalid_index");
            ct.ThrowIfCancellationRequested();
        });
    }
}
