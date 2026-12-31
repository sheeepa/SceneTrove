using System.Security.Cryptography;
using System.Text.Json;
using SceneTrove.Kernel;
using SceneTrove.Modules.Catalog.Contracts;
using SceneTrove.Modules.Metadata.Contracts;

namespace SceneTrove.Adapters.Storage;

public sealed record SnapshotMember(AssetReference Item,string Key,long Bytes,string Hash,string Rights);
public sealed record SourceCoverage(string Id,bool Online,long Files);

public static class MigrationSnapshot
{
    // Read the closed snapshot before resetting any scope. A re-hashed archive must
    // still match its catalog and the explicit permissions on this exact revision.
    public static SourceCoverage[] Verify(string file,string library,SnapshotMember[] members,
        IReadOnlyDictionary<string,string[]> omitted,CancellationToken ct)=>
        SecondLibrary.ReadOnly(file,library,[],ct,tx=>
        {
            if(members.Length is <1 or >2048 || members.Select(m=>m.Item).Distinct().Count()!=members.Length)
                throw new ReadFailure("invalid_archive");
            foreach(var m in members)
            {
                ct.ThrowIfCancellationRequested();
                tx.Visible(m.Item);
                var text=tx.Text("SELECT body FROM files WHERE id=$p0 AND rev=$p1 AND live=1",m.Item.AssetId,m.Item.Revision);
                var row=Tx.Decode<StoredAsset>(text??throw new ReadFailure("invalid_archive"));
                if(row.Reference(library)!=m.Item || row.SourceId+"/"+row.File.Key!=m.Key ||
                    row.File.Bytes!=m.Bytes || row.File.Sha256!=m.Hash)throw new ReadFailure("archive_changed");
                var grant=tx.Text("SELECT body FROM provenance WHERE asset=$p0 AND rev=$p1",m.Item.AssetId,m.Item.Revision);
                var rights=Tx.Decode<Rights>(grant??throw new ReadFailure("copy_not_approved"));
                if(!RelationProjection.MayCopy(rights,m.Item) ||
                    Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(rights)))!=m.Rights)
                    throw new ReadFailure("copy_not_approved");
            }
            foreach(var (source,keys) in omitted)
            {
                ct.ThrowIfCancellationRequested();
                if(keys.Length==0)continue;
                if(tx.Number("""
                    SELECT count(*) FROM files WHERE source=$p0 AND live=1
                      AND json_extract(body,'$.File.Key') IN (SELECT value FROM json_each($p1))
                    """,source,Tx.Encode(keys))!=keys.Length)throw new ReadFailure("invalid_archive");
            }
            return tx.All("""
                SELECT r.id,r.online,COUNT(f.id) FROM roots r LEFT JOIN files f ON r.id=f.source AND f.live=1
                WHERE r.linked=1 GROUP BY r.id,r.online ORDER BY r.id LIMIT 4097
                """,v=>new SourceCoverage(v.GetString(0),v.GetInt64(1)==1,v.GetInt64(2)));
        });
}
