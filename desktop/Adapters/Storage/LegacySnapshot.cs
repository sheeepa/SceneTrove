using Microsoft.Data.Sqlite;
using System.Security.Cryptography;
using System.Text;
using SceneTrove.Kernel;

namespace SceneTrove.Adapters.Storage;

public sealed record LegacyRoot(string Id, string Path, string Label, string State, string Phase, byte[] Identity,
    bool Watch, int Assets, bool Hidden);
public sealed record LegacyAsset(string Id, string Source, string Key, long Revision, string Kind, byte[] Evidence,
    long Bytes, string? Digest);
public sealed record LegacyDependency(string Asset, string Role, string Key, string? Digest);
public sealed record LegacyRule(string Source, string Action, string Folder, string Value, byte[] Anchor, byte[] Peer);
public sealed record LegacyMark(string Asset, byte[] Evidence);
public sealed record LegacyNote(string Asset, byte[] Evidence, string Note, string Form);
public sealed record LegacyScene(string Id, string Name, string Note, long Revision, bool File);
public sealed record LegacyChoice(string Scene, string Entry, string Asset, byte[] Evidence, long? Revision,
    bool Chosen, string Note);
public sealed record LegacyClaim(string Asset, bool Pack, string Author, string Site, string License, string Proof,
    string Uses);
public sealed record LegacyPreset(string Id, string Publisher, uint Version, string Document, byte[] Digest, bool Enabled);
public sealed record LegacyCheck(string Id, long Generation, string Status);
public sealed record LegacyTotals(long FileVersions, long Decisions, long PackEdits, long Relations, long Provenance,
    long Units, long Recipes, long WorkshopRuns, long Deliveries);

// The old schema is never attached to a writable database. Accept only a host-created, pinned copy.
// Raw SQL is fixed in this reader; neither SQL nor paths from a prior library are executed.
public sealed record LegacySnapshot(LegacyRoot[] Roots, LegacyAsset[] Assets, LegacyDependency[] Dependencies,
    LegacyRule[] Rules, LegacyMark[] Favorites, LegacyMark[] Basket, LegacyMark[] Covers, LegacyNote[] Notes,
    LegacyScene[] Scenes, LegacyChoice[] Entries, LegacyClaim[] Rights, LegacyPreset[] Presets, LegacyCheck[] Checks,
    LegacyTotals History)
{
    const string SchemaDigest = "a06d350fc6f4382d10edf5215fb4abac4bbd1eb6035cd4768ee0d6387d86d963";
    const string MigrationsDigest = "6b232d61fc6cc6e074bb9a4d648441f9f5ad6abae078442e1fd66ddc866a58d8";

    public static LegacySnapshot Read(string snapshot, string expectedId, CancellationToken ct)
    {
        const string prefix = "scenetrove-v15-";
        var temp = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath()));
        if (!Path.IsPathFullyQualified(snapshot) || !Guid.TryParseExact(expectedId, "N", out _) ||
            Path.GetDirectoryName(snapshot) != temp || !Path.GetFileName(snapshot).StartsWith(prefix, StringComparison.Ordinal) ||
            !Guid.TryParseExact(Path.GetFileNameWithoutExtension(snapshot)[prefix.Length..], "N", out _) ||
            Path.GetExtension(snapshot) != ".sqlite" || new FileInfo(snapshot).LinkTarget != null)
            throw new ReadFailure("invalid_legacy");
        try
        {
            using var db = new SqliteConnection(new SqliteConnectionStringBuilder
            {
                DataSource = new Uri(snapshot).AbsoluteUri + "?mode=ro&immutable=1",
                Mode = SqliteOpenMode.ReadOnly, Pooling = false, Cache = SqliteCacheMode.Private, DefaultTimeout = 3
            }.ToString());
            db.Open();
            var handle = db.Handle ?? throw new ReadFailure("invalid_legacy");
            using var cancel = ct.Register(() => SQLitePCL.raw.sqlite3_interrupt(handle));
            if (SQLitePCL.raw.sqlite3_db_config(handle, SQLitePCL.raw.SQLITE_DBCONFIG_DEFENSIVE, 1, out int enabled)
                != SQLitePCL.raw.SQLITE_OK || enabled != 1) throw new ReadFailure("invalid_legacy");
            SQLitePCL.raw.sqlite3_limit(handle, SQLitePCL.raw.SQLITE_LIMIT_LENGTH, 16 * 1024 * 1024);
            using var init = db.CreateCommand();
            init.CommandText = "PRAGMA trusted_schema=OFF; PRAGMA query_only=ON; PRAGMA temp_store=MEMORY;";
            init.ExecuteNonQuery();
            var reader = new Reader(db, ct);
            reader.Verify(expectedId);
            return reader.Extract();
        }
        catch (Exception) when (ct.IsCancellationRequested) { throw new OperationCanceledException(ct); }
        catch (Exception error) when (error is SqliteException or InvalidOperationException or FormatException or
            OverflowException or InvalidCastException or ArgumentException)
        { throw new ReadFailure("invalid_legacy"); }
    }

    sealed class Reader(SqliteConnection db, CancellationToken ct)
    {
        long remaining = 64L << 20;

        T[] List<T>(string sql, Func<SqliteDataReader, T> map, int max = 65536)
        {
            using var command = db.CreateCommand();
            command.CommandText = sql;
            using var rows = command.ExecuteReader();
            var list = new List<T>();
            while (rows.Read())
            {
                ct.ThrowIfCancellationRequested();
                if (list.Count >= max) throw new ReadFailure("over_budget");
                list.Add(map(rows));
            }
            return list.ToArray();
        }

        string Text(SqliteDataReader r, int i, int limit = 256)
        {
            string value = r.GetString(i);
            if (value.Length > limit || value.Contains('\0') || (remaining -= Encoding.UTF8.GetByteCount(value)) < 0)
                throw new ReadFailure("over_budget");
            return value;
        }

        byte[] Binary(SqliteDataReader r, int i, int max = 32)
        {
            if (r[i] is not byte[] bytes || bytes.Length > max || (remaining -= bytes.Length) < 0)
                throw new ReadFailure("invalid_legacy");
            return bytes;
        }

        string? Digest(SqliteDataReader r, int i)
        {
            if (r.IsDBNull(i)) return null;
            var bytes = Binary(r, i);
            if (bytes.Length != 32) throw new ReadFailure("invalid_legacy");
            return Convert.ToHexStringLower(bytes);
        }

        string Scalar(string query) => List(query, r => Text(r, 0), 1).Single();

        string Hash(string query, int count)
        {
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var records = List(query, row =>
            {
                for (int i = 0; i < row.FieldCount; ++i)
                {
                    string field = Text(row, i, 32768);
                    // Match the prior native migration reader's sole permitted EOL difference.
                    if (row.FieldCount == 2 && i == 1 && field.EndsWith("\r\n", StringComparison.Ordinal))
                        field = field[..^2] + "\n";
                    hash.AppendData(Encoding.UTF8.GetBytes(field + "\0"));
                }
                return true;
            }, count);
            if (records.Length != count) throw new ReadFailure("invalid_legacy");
            return Convert.ToHexStringLower(hash.GetHashAndReset());
        }

        internal void Verify(string expectedId)
        {
            ct.ThrowIfCancellationRequested();
            if (Scalar("PRAGMA query_only") != "1" || Scalar("PRAGMA trusted_schema") != "0" ||
                Scalar("PRAGMA user_version") != "26" ||
                Hash("SELECT type,name,tbl_name,sql FROM sqlite_schema WHERE name NOT LIKE 'sqlite_%' ORDER BY type,name",
                     109) != SchemaDigest ||
                Hash("SELECT version,script FROM migrations ORDER BY version", 26) != MigrationsDigest ||
                Scalar("SELECT profile_id FROM profile WHERE singleton=1") != "library-" + expectedId ||
                Scalar("PRAGMA integrity_check(1)") != "ok" || List("PRAGMA foreign_key_check", _ => true, 1).Length > 0)
                throw new ReadFailure("invalid_legacy");
            if (Scalar("""
                SELECT EXISTS(SELECT 1 FROM operations WHERE state NOT IN ('completed','committed','undone'))
                    OR EXISTS(SELECT 1 FROM file_runs WHERE state='accepted')
                    OR EXISTS(SELECT 1 FROM workshop_runs WHERE phase NOT IN ('complete','held'))
                    OR EXISTS(SELECT 1 FROM scans WHERE phase='scanning')
                    OR EXISTS(SELECT 1 FROM links WHERE phase='scanning')
                    OR EXISTS(SELECT 1 FROM validator_checks WHERE status='active')
                    OR EXISTS(SELECT 1 FROM jobs WHERE state IN ('running','leased'))
                    OR EXISTS(SELECT 1 FROM attempts WHERE state='running')
                """) != "0") throw new ReadFailure("legacy_in_progress");
        }

        internal LegacySnapshot Extract()
        {
            var roots = List("""
                SELECT s.id,l.root,l.label,s.state,l.phase,s.identity,p.watch,
                  (SELECT count(*) FROM assets a WHERE a.source_id=s.id AND a.state='available' AND a.hidden=0),
                  EXISTS(SELECT 1 FROM assets a WHERE a.source_id=s.id AND a.hidden=1)
                FROM sources s JOIN links l ON s.id=l.source_id JOIN pack_policy p ON p.source_id=s.id
                ORDER BY s.id
                """, r => new LegacyRoot(Text(r, 0), Text(r, 1, 32760), Text(r, 2, 1024), Text(r, 3),
                    Text(r, 4), Binary(r, 5, 8192), r.GetBoolean(6), r.GetInt32(7), r.GetBoolean(8)), 4096);

            // Only assets referenced by a prior human decision need a cross-version identity proof.
            var assets = List("""
                WITH selected(id) AS (
                    SELECT asset_id FROM favorites UNION SELECT asset_id FROM basket
                    UNION SELECT asset_id FROM corrections UNION SELECT asset_id FROM entries
                    UNION SELECT asset_id FROM album_covers UNION SELECT asset_id FROM provenance_scope)
                SELECT a.id,a.source_id,a.object_key,a.revision,a.kind,a.evidence,d.bytes,h.content
                FROM selected i JOIN assets a ON a.id=i.id JOIN discovered d ON d.asset_id=a.id
                    AND d.source_id=a.source_id AND d.stamp=a.evidence AND d.object_key=a.object_key
                    JOIN file_history h ON h.asset_id=a.id AND h.revision=a.revision AND h.evidence=a.evidence
                WHERE a.state='available' AND a.hidden=0
                """, r => new LegacyAsset(Text(r, 0), Text(r, 1), Text(r, 2, 4096), r.GetInt64(3), Text(r, 4),
                    Binary(r, 5), r.GetInt64(6), Digest(r, 7)));
            var selected = assets.Select(a => a.Id).ToHashSet();
            var dependencies = List("""
                SELECT e.asset_id,e.role,e.path,e.digest FROM exchange_links e JOIN assets a
                 ON a.id=e.asset_id AND a.revision=e.revision AND a.state='available' ORDER BY e.asset_id,e.position
                """, r => selected.Contains(Text(r, 0)) ?
                    new LegacyDependency(Text(r, 0), Text(r, 1), Text(r, 2, 4096), Digest(r, 3)) : null, 524288)
                .OfType<LegacyDependency>().ToArray();
            var rules = List("""
                SELECT p.source_id,r.action,r.path,r.value,r.anchor,r.peer FROM pack_rules r
                  JOIN pack_policy p ON p.head=r.op ORDER BY p.source_id,r.action,r.path
                """, r => new LegacyRule(Text(r, 0), Text(r, 1), Text(r, 2, 4096), Text(r, 3, 4096),
                    Binary(r, 4), Binary(r, 5)));
            LegacyMark Mark(SqliteDataReader r) => new(Text(r, 0), Binary(r, 1));
            var favorites = List("SELECT asset_id,evidence FROM favorites ORDER BY rowid", Mark);
            var basket = List("SELECT asset_id,evidence FROM basket ORDER BY ordinal", Mark, 512);
            var covers = List("""
                SELECT c.asset_id,c.evidence FROM album_covers c JOIN album_members m
                 ON c.asset_id=m.asset_id AND c.pack_id=m.pack_id WHERE c.asset_id IS NOT NULL
                """, Mark);
            var notes = List("""
                SELECT c.asset_id,c.evidence,coalesce(c.note,''),coalesce(c.form,'unknown')
                FROM corrections c JOIN assets a ON c.asset_id=a.id AND c.evidence=a.evidence
                WHERE c.seq=(SELECT max(seq) FROM corrections x WHERE x.asset_id=c.asset_id AND x.evidence=c.evidence)
                  AND (c.note IS NOT NULL OR c.form IS NOT NULL)
                """, r => new LegacyNote(Text(r, 0), Binary(r, 1), Text(r, 2, 2048), Text(r, 3)));
            var scenes = List("SELECT id,title,note,revision,project_file FROM scenes WHERE archived=0 ORDER BY rowid",
                r => new LegacyScene(Text(r, 0), Text(r, 1, 128), Text(r, 2, 2048), r.GetInt64(3), r.GetBoolean(4)));
            var choices = List("""
                SELECT e.scene_id,e.entry_id,e.asset_id,e.reviewed_evidence,
                  (SELECT d.revision FROM decision_history d WHERE d.entry_id=e.entry_id AND d.asset_id=e.asset_id
                   AND d.scene_id=e.scene_id AND d.plan_revision=s.revision ORDER BY d.seq DESC LIMIT 1),
                   e.chosen,e.note
                FROM entries e JOIN scenes s ON s.id=e.scene_id AND s.archived=0 ORDER BY e.scene_id,e.ordinal
                """, r => new LegacyChoice(Text(r, 0), Text(r, 1), Text(r, 2), Binary(r, 3),
                    r.IsDBNull(4) ? null : r.GetInt64(4), r.GetBoolean(5), Text(r, 6, 2048)));
            var rights = List("""
                SELECT s.asset_id,p.pack,p.creator,p.site,p.license,p.proof,p.uses
                FROM provenance p JOIN provenance_scope s ON p.seq=s.seq
                  JOIN assets a ON a.id=s.asset_id AND a.revision=s.revision AND a.evidence=s.evidence
                  JOIN album_members m ON m.asset_id=a.id
                WHERE p.withdrawn=0 AND p.reviewed>0 AND length(trim(p.reviewer))>0
                    AND p.owner=CASE WHEN p.pack THEN m.pack_id ELSE a.id END
                    AND p.seq=(SELECT max(x.seq) FROM provenance x WHERE x.owner=p.owner AND x.pack=p.pack)
                """, r => new LegacyClaim(Text(r, 0), r.GetBoolean(1), Text(r, 2, 1024), Text(r, 3, 1024),
                    Text(r, 4, 1024), Text(r, 5, 1024), Text(r, 6, 5)));
            var presets = List("SELECT id,publisher,version,document,digest,enabled FROM validators ORDER BY id",
                r => new LegacyPreset(Text(r, 0), Text(r, 1), checked((uint)r.GetInt64(2)),
                    Text(r, 3, 32768), Binary(r, 4), r.GetBoolean(5)), 32);
            var checks = List("SELECT id,generation,status FROM validator_checks ORDER BY rowid",
                r => new LegacyCheck(Text(r, 0), r.GetInt64(1), Text(r, 2)));
            var history = List("""
                SELECT (SELECT count(*) FROM file_history),(SELECT count(*) FROM decision_history),
                 (SELECT count(*) FROM pack_edits),(SELECT count(*) FROM relation_actions),
                 (SELECT count(*) FROM provenance),(SELECT count(*) FROM unit_decisions),
                 (SELECT count(*) FROM workshop_recipes),(SELECT count(*) FROM workshop_runs),
                 (SELECT count(*) FROM file_runs)
                """, r => new LegacyTotals(r.GetInt64(0), r.GetInt64(1), r.GetInt64(2), r.GetInt64(3),
                    r.GetInt64(4), r.GetInt64(5), r.GetInt64(6), r.GetInt64(7), r.GetInt64(8)), 1).Single();
            return new(roots, assets, dependencies, rules, favorites, basket, covers, notes, scenes, choices, rights,
                presets, checks, history);
        }
    }
}
