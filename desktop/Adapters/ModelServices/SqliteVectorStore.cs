using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using SceneTrove.Kernel;
using SceneTrove.Modules.Catalog.Contracts;
using SceneTrove.Modules.Models.Contracts;
using SceneTrove.Modules.Search.Contracts;
namespace SceneTrove.Adapters.Models;

// Only the standalone legacy adapter uses local heads. Managed and secondary reads use the catalog decision.
public sealed partial class SqliteVectorStore(string home, string libraryId,IIndexPublication? publication=null) : IVectorStore
{
    readonly object gate = new();
    readonly string root = Path.Combine(ModelFiles.Check(home), "ModelsV1", "Indexes");
    SqliteConnection? db;
    FileStream? lease;
    readonly List<IDisposable> pins = [];
    bool disposed;

    SqliteConnection Open()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (db != null) return db;
        if (external) throw new ReadFailure("invalid_index");
        ModelFiles.Space(home, 1 << 24);
        ModelFiles.Folder(ModelFiles.Folder(home, "ModelsV1"), "Indexes");
        var file = Path.Combine(root, "vectors.sqlite");
        foreach (var ext in new[] { "", "-journal", "-wal", "-shm" })
        {
            ModelFiles.Check(file + ext, false);
            if (File.Exists(file + ext)) using (ModelFiles.Open(file + ext)) { }
        }
        var lockFile = ModelFiles.Check(Path.Combine(root, "writer.lock"), false);
        lease = new FileStream(lockFile, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        try
        {
            if (lease.Length != 0) throw new ReadFailure("invalid_index");
            if (OperatingSystem.IsWindows())
            {
                pins.Add(ModelFiles.PinDirectory(home));
                pins.Add(ModelFiles.PinDirectory(Path.Combine(home, "ModelsV1")));
                pins.Add(ModelFiles.PinDirectory(root));
            }
            bool existing = File.Exists(file);
            if (!existing)
            {
                if (new[] { "-journal", "-wal", "-shm" }.Any(ext => Path.Exists(file + ext)))
                    throw new ReadFailure("invalid_index");
                ModelFiles.New(file, []);
            }
            db = new SqliteConnection(new SqliteConnectionStringBuilder
            {
                DataSource = file, Mode = SqliteOpenMode.ReadWrite, Pooling = false,
                Cache = SqliteCacheMode.Private, ForeignKeys = true, DefaultTimeout = 2
            }.ToString());
            db.Open();
            using var protect = Command("PRAGMA trusted_schema=OFF; PRAGMA synchronous=FULL;");
            protect.ExecuteNonQuery();
            if (existing)
            {
                ValidateOwner();
                using var schema = Command("SELECT count(*) FROM sqlite_master WHERE type='table' AND name IN ('heads','members','generations','payloads')");
                if (Convert.ToInt64(schema.ExecuteScalar()) != 4) throw new ReadFailure("invalid_index");
                return db;
            }
            using var ddl = Command("""
                PRAGMA journal_mode=DELETE;
                BEGIN IMMEDIATE;
                CREATE TABLE heads(
                    singleton INTEGER PRIMARY KEY CHECK(singleton=1), version INTEGER NOT NULL,
                    library TEXT NOT NULL, epoch TEXT NOT NULL, active TEXT, previous TEXT, pending TEXT);
                CREATE TABLE generations(
                    id TEXT PRIMARY KEY, scope TEXT NOT NULL, catalog TEXT NOT NULL, profile TEXT NOT NULL,
                    space TEXT NOT NULL, caption TEXT, total INTEGER NOT NULL CHECK(total>0), seal TEXT);
                CREATE TABLE payloads(
                    key TEXT PRIMARY KEY, value BLOB NOT NULL, digest TEXT NOT NULL);
                CREATE TABLE members(
                    gen TEXT NOT NULL REFERENCES generations(id) ON DELETE CASCADE,
                    ordinal INTEGER NOT NULL CHECK(ordinal>=0), asset TEXT NOT NULL, rev TEXT NOT NULL,
                    doc TEXT NOT NULL REFERENCES payloads(key), picture TEXT REFERENCES payloads(key),
                    label TEXT REFERENCES payloads(key), subject TEXT NOT NULL, digest TEXT NOT NULL,
                    PRIMARY KEY(gen,ordinal), UNIQUE(gen,asset));
                INSERT INTO heads(singleton,version,library,epoch) VALUES (1,1,$id,'empty');
                COMMIT;
                """, ("$id", libraryId));
            ddl.ExecuteNonQuery();
            ValidateOwner();
            return db;
        }
        catch { Close(); throw; }
    }

    void ValidateOwner()
    {
        using var check = Command("SELECT count(*) FROM heads WHERE version=1 AND singleton=1 AND library=$id", ("$id", libraryId));
        if (Convert.ToInt64(check.ExecuteScalar()) != 1) throw new ReadFailure("invalid_index");
    }

    SqliteTransaction? transaction;
    SqliteCommand Command(string text, params (string Name, object? Value)[] values)
    {
        var cmd = (db ?? throw new ReadFailure("invalid_index")).CreateCommand();
        cmd.Transaction = transaction;
        cmd.CommandText = text;
        foreach (var arg in values) cmd.Parameters.AddWithValue(arg.Name, arg.Value ?? DBNull.Value);
        return cmd;
    }

    void Commit(Action body)
    {
        lock (gate)
        {
            using var tx = Open().BeginTransaction();
            transaction = tx;
            try { body(); tx.Commit(); }
            finally { transaction = null; }
        }
    }

    static string? NullableString(SqliteDataReader rows, int index) => rows.IsDBNull(index) ? null : rows.GetString(index);

    static string HashData(string key, ReadOnlySpan<byte> bytes)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(Encoding.UTF8.GetBytes(key));
        hash.AppendData(bytes);
        return Convert.ToHexString(hash.GetHashAndReset());
    }

    byte[]? ReadValue(string key)
    {
        lock (gate)
        {
            Open();
            using var cmd = Command("SELECT value,digest FROM payloads WHERE key=$key", ("$key", key));
            using var rows = cmd.ExecuteReader();
            return rows.Read() ? CheckedValue(rows, 0, key) : null;
        }
    }

    static byte[] CheckedValue(SqliteDataReader rows, int index, string key)
    {
        if (rows.GetBytes(index, 0, null, 0, 0) is <= 0 or > 16384) throw new ReadFailure("invalid_index");
        var bytes = (byte[])rows[index];
        if (HashData(key, bytes) != rows.GetString(index + 1)) throw new ReadFailure("invalid_index");
        return bytes;
    }

    void WriteValue(string key, byte[] content)
    {
        lock (gate)
        {
            Open();
            using var cmd = Command("INSERT OR IGNORE INTO payloads (key,value,digest) VALUES ($k,$v,$h)",
                ("$k", key), ("$v", content), ("$h", HashData(key, content)));
            if (cmd.ExecuteNonQuery() == 0 && !(ReadValue(key) ?? []).AsSpan().SequenceEqual(content))
                throw new ReadFailure("invalid_index");
        }
    }

    static float[] ParseVector(byte[] bytes)
    {
        if (bytes.Length != 3072 || !BitConverter.IsLittleEndian) throw new ReadFailure("invalid_index");
        var values = MemoryMarshal.Cast<byte,float>(bytes).ToArray();
        double norm = values.Sum(v => (double)v * v);
        if (!double.IsFinite(norm) || Math.Abs(norm - 1) > .002) throw new ReadFailure("invalid_index");
        return values;
    }

    public float[]? LoadVector(string key) => ReadValue(key) is { } bytes ? ParseVector(bytes) : null;
    public void SaveVector(string key, float[] values) => WriteValue(key, MemoryMarshal.AsBytes(values.AsSpan()).ToArray());
    public Analysis? LoadAnalysis(string key) => ReadValue(key) is { } bytes ?
        JsonSerializer.Deserialize<Analysis>(bytes) ?? throw new ReadFailure("invalid_index") : null;
    public void SaveAnalysis(string key, Analysis value) => WriteValue(key, JsonSerializer.SerializeToUtf8Bytes(value));

    void Close()
    {
        db?.Dispose();
        db = null;
        foreach (var pin in pins) pin.Dispose();
        pins.Clear();
        lease?.Dispose();
        lease = null;
    }

    public void Dispose()
    {
        lock (gate)
        {
            disposed = true;
            Close();
        }
    }
}
