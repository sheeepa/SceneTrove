using SceneTrove.Kernel;
using SceneTrove.Modules.Metadata.Contracts;

namespace SceneTrove.Adapters.Storage;

internal static class Schema
{
    // A single monotonically increasing SQLite format is the compatibility fence.
    // Each step belongs to one module and advances its own revision by exactly one.
    // Add a step once here. Both new stores and approved upgrades run the same plan.
    sealed record Step(int Format,BuiltinId Owner,int Revision,string[] Tables,
        Action<Tx,MetadataBook,CancellationToken> Apply);
    static readonly Dictionary<BuiltinId,string[]> Baseline=new()
    {
        [BuiltinId.Library]=["profile","roots","events","consumers","operations"],
        [BuiltinId.Catalog]=["packs","files","versions","facts","rules","scans","scan_files"],
        [BuiltinId.Preview]=["previews"],
        [BuiltinId.Metadata]=["metadata","provenance"],
        [BuiltinId.Selection]=["collections","selections","annotations"],
        [BuiltinId.Relations]=["relations"],
        [BuiltinId.Models]=["index_work"],
        [BuiltinId.Validation]=["presets","checks"]
    };
    static readonly Step[] Steps=
    [
        new(2,BuiltinId.Metadata,2,["metadata_rows"],(tx,book,ct)=>
        {
            MetadataRows.Create(tx);
            if(book.Version>0)MetadataRows.Upgrade(tx,book,ct);
        }),
        new(3,BuiltinId.Metadata,3,["products"],(tx,_,_)=>AddProducts(tx)),
        new(4,BuiltinId.Metadata,4,["vocabulary"],(tx,_,_)=>AddVocabulary(tx))
    ];

    static Schema()
    {
        var versions=Baseline.Keys.ToDictionary(id=>id,_=>1);
        var tables=Baseline.Values.SelectMany(rows=>rows).ToArray();
        var names=tables.ToHashSet(StringComparer.OrdinalIgnoreCase);
        if(names.Count!=tables.Length)throw new InvalidOperationException("Duplicate table owner");
        int format=1;
        foreach(var step in Steps)
        {
            if(step.Format!=++format || !Enum.IsDefined(step.Owner) ||
                step.Revision!=versions.GetValueOrDefault(step.Owner)+1 ||
                step.Tables.Any(name=>!names.Add(name)))throw new InvalidOperationException("Invalid migration step");
            versions[step.Owner]=step.Revision;
        }
    }

    internal static int Latest=>Steps[^1].Format;
    internal static bool Supports(long format)=>format>=1 && format<=Latest;

    internal static void VerifyTables(Tx tx,string failure)
    {
        long format=tx.Number("PRAGMA user_version");
        if(!Supports(format))throw new ReadFailure(failure);
        var actual=tx.All("SELECT name FROM sqlite_schema WHERE type='table' AND upper(sql) LIKE 'CREATE TABLE %'",
            row=>row.GetString(0)).ToHashSet(StringComparer.Ordinal);
        var expected=Baseline.Values.SelectMany(names=>names)
            .Concat(Steps.Where(s=>s.Format<=format).SelectMany(s=>s.Tables));
        if(!actual.IsSupersetOf(expected))throw new ReadFailure(failure);
    }

    // The caller owns the transaction, backup and trusted confirmation. Cancellation
    // rolls back the DDL, metadata rows, format stamp and event together.
    internal static void Advance(Tx tx,MetadataBook book,CancellationToken ct)
    {
        var original=tx.Number("PRAGMA user_version");
        VerifyTables(tx,"invalid_library");
        if(original>=3)_=DocumentStore.Products(tx);
        if(original>=4)_=DocumentStore.Vocabulary(tx);
        foreach(var step in Steps)
        {
            if(step.Format<=original)continue;
            ct.ThrowIfCancellationRequested();
            if(tx.Number("PRAGMA user_version")!=step.Format-1)throw new ReadFailure("invalid_library");
            step.Apply(tx,book,ct);
            tx.Exec("PRAGMA user_version="+step.Format);
            VerifyTables(tx,"invalid_library");
        }
        ct.ThrowIfCancellationRequested();
    }

    internal static void AddProducts(Tx tx)
    {
        tx.Exec("""
            CREATE TABLE products(singleton INTEGER PRIMARY KEY CHECK(singleton=1),rev INTEGER NOT NULL,body TEXT NOT NULL);
            """);
    }

    internal static void AddVocabulary(Tx tx)
    {
        tx.Exec("""
            CREATE TABLE vocabulary(singleton INTEGER PRIMARY KEY CHECK(singleton=1),rev INTEGER NOT NULL,body TEXT NOT NULL);
            """);
    }

    public static void Create(Tx tx,string library)
    {
        tx.Exec("""
            CREATE TABLE profile(singleton INTEGER PRIMARY KEY CHECK(singleton=1),library_id TEXT UNIQUE NOT NULL,
                 scope_epoch INTEGER NOT NULL, catalog_rev INTEGER NOT NULL);
            CREATE TABLE roots(id TEXT PRIMARY KEY, path TEXT NOT NULL,identity TEXT NOT NULL,label TEXT NOT NULL,
                linked INTEGER NOT NULL,online INTEGER NOT NULL,watch INTEGER NOT NULL,rev INTEGER NOT NULL,
                phase TEXT NOT NULL,last_check INTEGER NOT NULL,files INTEGER NOT NULL,seen INTEGER NOT NULL);
            CREATE UNIQUE INDEX active_root ON roots(identity) WHERE linked=1;
            CREATE TABLE events(seq INTEGER PRIMARY KEY AUTOINCREMENT, topic TEXT NOT NULL, subject TEXT NOT NULL,
                revision INTEGER NOT NULL, emitted INTEGER NOT NULL);
            CREATE TABLE consumers(name TEXT PRIMARY KEY, through_seq INTEGER NOT NULL);
            CREATE TABLE operations(id TEXT PRIMARY KEY,kind TEXT NOT NULL,digest TEXT NOT NULL,result TEXT NOT NULL);
            CREATE TABLE packs(id TEXT PRIMARY KEY,source TEXT NOT NULL REFERENCES roots,body TEXT NOT NULL,live INTEGER NOT NULL);
            CREATE INDEX source_packs ON packs(source,live);
            CREATE TABLE files(id TEXT PRIMARY KEY,source TEXT NOT NULL REFERENCES roots,rev INTEGER NOT NULL,body TEXT NOT NULL,
                live INTEGER NOT NULL);
            CREATE INDEX source_files ON files(source,live);
            CREATE TABLE versions(asset TEXT NOT NULL,rev INTEGER NOT NULL,body TEXT NOT NULL,PRIMARY KEY(asset,rev));
            CREATE TABLE facts(asset TEXT NOT NULL,rev INTEGER NOT NULL,body TEXT NOT NULL,PRIMARY KEY(asset,rev));
            CREATE TABLE previews(hash TEXT PRIMARY KEY,png BLOB NOT NULL);
            CREATE TABLE rules(source TEXT PRIMARY KEY REFERENCES roots,body TEXT NOT NULL);
            CREATE TABLE scans(source TEXT PRIMARY KEY REFERENCES roots,op TEXT UNIQUE NOT NULL,rev INTEGER NOT NULL,
                phase TEXT NOT NULL,step INTEGER NOT NULL,seen INTEGER NOT NULL,blocked INTEGER NOT NULL,updated INTEGER NOT NULL);
            CREATE TABLE scan_files(source TEXT NOT NULL REFERENCES roots,relative_key TEXT NOT NULL,body TEXT NOT NULL,
                PRIMARY KEY(source,relative_key));
            CREATE TABLE metadata(singleton INTEGER PRIMARY KEY CHECK(singleton=1),rev INTEGER NOT NULL,body TEXT NOT NULL);
            CREATE TABLE collections(singleton INTEGER PRIMARY KEY CHECK(singleton=1),rev INTEGER NOT NULL,body TEXT NOT NULL);
            CREATE TABLE relations(singleton INTEGER PRIMARY KEY CHECK(singleton=1),rev INTEGER NOT NULL,body TEXT NOT NULL);
            CREATE TABLE selections(singleton INTEGER PRIMARY KEY CHECK(singleton=1),rev INTEGER NOT NULL,body TEXT NOT NULL);
            CREATE TABLE annotations(singleton INTEGER PRIMARY KEY CHECK(singleton=1),rev INTEGER NOT NULL,body TEXT NOT NULL);
            CREATE TABLE provenance(asset TEXT NOT NULL,rev INTEGER NOT NULL,body TEXT NOT NULL,PRIMARY KEY(asset,rev));
            CREATE TABLE index_work(singleton INTEGER PRIMARY KEY CHECK(singleton=1),body TEXT NOT NULL);
            CREATE TABLE presets(id TEXT PRIMARY KEY,body TEXT NOT NULL);
            CREATE TABLE checks(op TEXT PRIMARY KEY,data TEXT NOT NULL);
            """);
        tx.Exec("INSERT INTO profile VALUES(1,$p0,1,1)",library);
        tx.Exec("PRAGMA user_version=1");
        Advance(tx,MetadataBook.Empty,CancellationToken.None);
    }
}
