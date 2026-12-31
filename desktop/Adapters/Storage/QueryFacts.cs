using SceneTrove.Kernel;
using SceneTrove.Modules.Catalog.Contracts;

namespace SceneTrove.Adapters.Storage;

// Do not read thumbnails, UE package metadata or historical observations into a search page.
public sealed record QueryFact(string Format,int? WidthMm,int? DepthMm,ImageSwatch? Swatch,FormatDependency[] Inputs);

public sealed partial class CatalogStore
{
    (CatalogStamp Stamp,IReadOnlyDictionary<string,QueryFact> Facts)? facts;

    public IReadOnlyDictionary<string,QueryFact> QueryFacts(CatalogStamp expected,CancellationToken ct)=>database.Read(tx=>
    {
        tx.Require(expected);
        if(facts is {} known && known.Stamp==expected) return known.Facts;
        var data=ReadAttributes(tx,null,ct);
        facts=(expected,data);
        return data;
    });

    internal static IReadOnlyDictionary<string,QueryFact> ReadAttributes(Tx tx,string[]? allowed,CancellationToken ct)
    {
        long remaining=64L<<20;
        var data=tx.All("""
            SELECT f.id,json_extract(x.body,'$.Format'),json_extract(x.body,'$.XyzMm[0]'),
                json_extract(x.body,'$.XyzMm[1]'),json_extract(x.body,'$.Swatch'),
                CASE WHEN json_extract(f.body,'$.Kind')='model' THEN json_extract(x.body,'$.References') END
            FROM files f JOIN roots r ON f.source=r.id JOIN facts x ON f.id=x.asset AND f.rev=x.rev
            WHERE r.linked=1 AND f.live=1 AND json_extract(f.body,'$.State')<>'pending'
              AND ($p0 IS NULL OR (r.online=1 AND r.phase='complete' AND
                    json_extract(f.body,'$.PackId') IN (SELECT value FROM json_each($p0))))
            LIMIT $p1
            """,r=>
        {
            ct.ThrowIfCancellationRequested();
            if(allowed!=null && (remaining-=r.GetString(0).Length*2L+r.GetString(1).Length*2L+
                (r.IsDBNull(5)?0:r.GetString(5).Length*2L)+160)<0)throw new ReadFailure("over_budget");
            int? Axis(int i)=>!r.IsDBNull(i) && r.GetInt64(i) is >0 and <=int.MaxValue ? r.GetInt32(i):null;
            var fact=new QueryFact(r.GetString(1),Axis(2),Axis(3),
                r.IsDBNull(4)?null:Tx.Decode<ImageSwatch>(r.GetString(4),1024),
                r.IsDBNull(5)?[]:Tx.Decode<FormatDependency[]>(r.GetString(5),4<<20));
            return (Id:r.GetString(0),Fact:fact);
        },allowed==null?null:Tx.Encode(allowed),allowed==null?-1:250001)
            .ToDictionary(x=>x.Id,x=>x.Fact,StringComparer.Ordinal);
        if(allowed!=null && data.Count>250000)throw new ReadFailure("over_budget");
        return data;
    }
}
