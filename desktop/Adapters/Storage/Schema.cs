namespace SceneTrove.Adapters.Storage;

internal static class Schema
{
    internal static void AddProducts(Tx tx)
    {
        tx.Exec("""
            CREATE TABLE products(singleton INTEGER PRIMARY KEY CHECK(singleton=1),rev INTEGER NOT NULL,body TEXT NOT NULL);
            PRAGMA user_version=3;
            """);
    }

    internal static void AddVocabulary(Tx tx)
    {
        tx.Exec("""
            CREATE TABLE vocabulary(singleton INTEGER PRIMARY KEY CHECK(singleton=1),rev INTEGER NOT NULL,body TEXT NOT NULL);
            PRAGMA user_version=4;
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
        MetadataRows.Create(tx);
        AddProducts(tx);
        AddVocabulary(tx);
        tx.Exec("INSERT INTO profile VALUES(1,$p0,1,1)",library);
    }
}
