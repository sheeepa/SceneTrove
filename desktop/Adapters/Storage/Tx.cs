using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Data.Sqlite;
using SceneTrove.Kernel;

namespace SceneTrove.Adapters.Storage;

// Storage-private. Business modules receive only their typed ports.
internal sealed class Tx(SqliteConnection connection,SqliteTransaction? transaction,string library,string instance)
{
    internal static readonly JsonSerializerOptions Json = new()
    {
        AllowDuplicateProperties=false, RespectNullableAnnotations=true, RespectRequiredConstructorParameters=true,
        UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow, MaxDepth=48
    };

    public static string Encode<T>(T value) => JsonSerializer.Serialize(value,Json);
    public static T Decode<T>(string body,int limit=4*1024*1024)
    {
        if (Encoding.UTF8.GetByteCount(body)>limit) throw new ReadFailure("over_budget");
        return JsonSerializer.Deserialize<T>(body,Json) ?? throw new ReadFailure("invalid_record");
    }

    SqliteCommand Command(string sql,object?[] args)
    {
        var cmd=connection.CreateCommand();
        cmd.Transaction=transaction;
        cmd.CommandText=sql;
        for(int i=0;i<args.Length;i++) cmd.Parameters.AddWithValue("$p"+i,args[i]??DBNull.Value);
        return cmd;
    }

    public int Exec(string sql,params object?[] args)
    {
        using var cmd=Command(sql,args);
        return cmd.ExecuteNonQuery();
    }

    public object? Scalar(string sql,params object?[] args)
    {
        using var cmd=Command(sql,args);
        return cmd.ExecuteScalar();
    }

    public long Number(string sql,params object?[] args) => Scalar(sql,args) is long value ? value : 0;
    public string? Text(string sql,params object?[] args) => Scalar(sql,args) as string;
    public T[] All<T>(string sql,Func<SqliteDataReader,T> map,params object?[] args)
    {
        using var cmd=Command(sql,args);
        using var reader=cmd.ExecuteReader();
        var values=new List<T>();
        while(reader.Read()) values.Add(map(reader));
        return values.ToArray();
    }

    public CatalogStamp Stamp() => All("SELECT scope_epoch,catalog_rev FROM profile WHERE singleton=1",
        r=>new CatalogStamp(library,instance,r.GetInt64(0).ToString(),r.GetInt64(1).ToString())).Single();

    public void Require(CatalogStamp expected)
    {
        if (Stamp()!=expected) throw new ReadFailure("stale_snapshot");
    }

    public void Visible(AssetReference asset,bool cachedMetadata=false)
    {
        if (asset.LibraryId!=library || Number("""
            SELECT EXISTS(SELECT 1 FROM files f JOIN roots s ON s.id=f.source
            WHERE f.id=$p0 AND f.live=1 AND s.linked=1 AND (s.online=1 OR ($p2=1 AND s.phase='offline')) AND f.rev=$p1)
            """,asset.AssetId,asset.Revision,cachedMetadata?1:0)!=1) throw new ReadFailure("not_available");
    }

    public bool ReplacesRows { get; private set; }
    public bool Changed { get; private set; }
    public long Emit(string topic,string subject,bool scope=false,bool catalog=false,bool appendOnly=false)
    {
        if (appendOnly && (scope || !catalog || topic!="append")) throw new ReadFailure("invalid_input");
        Changed=true;
        ReplacesRows |= scope || catalog && !appendOnly;
        if (scope || catalog)
            Exec("UPDATE profile SET scope_epoch=scope_epoch+$p0, catalog_rev=catalog_rev+1",scope?1:0);
        return Number("""
            INSERT INTO events(topic,subject,revision,emitted)
            VALUES($p0,$p1,(SELECT catalog_rev FROM profile),$p2) RETURNING seq
            """,topic,subject,DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
    }

    public string? Receipt(string id,string kind,string? digest)
    {
        if (!Guid.TryParseExact(kind=="metadata" && id.StartsWith("edit-",StringComparison.Ordinal)?id[5..]:id,"N",out _)) throw new ReadFailure("invalid_operation");
        var row=All("SELECT kind,digest,result FROM operations WHERE id=$p0",
            r=>(Kind:r.GetString(0),Digest:r.GetString(1),Result:r.GetString(2)),id).SingleOrDefault();
        if (row.Kind==null) return null;
        if (row.Kind!=kind || digest!=null && digest!=row.Digest) throw new ReadFailure("operation_mismatch");
        return row.Result;
    }
    public void Record(string id,string kind,string digest,string result) =>
        Exec("INSERT INTO operations VALUES($p0,$p1,$p2,$p3)",id,kind,digest,result);

    public static string Digest<T>(T value) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value,Json)));
}
