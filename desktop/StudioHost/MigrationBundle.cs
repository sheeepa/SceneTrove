using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SceneTrove.Adapters.Platform;
using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;
using static SceneTrove.StudioHost.ArchivePreflight;

namespace SceneTrove.StudioHost;

internal sealed record MoveSource(string SourceId,bool Online,int Registered,int Included,string[] OmittedKeys);
internal sealed record SnapshotPart(string Name,long Bytes,string Sha256);
internal sealed record MoveDocument(int Version,string CatalogRevision,long Sequence,
    ArchiveContents Selection,MoveSource[] Sources,SnapshotPart[] Snapshot)
{
    public string ExternalReferences=>"reconnect-and-review";
    public string Index=>"rebuild";
}

internal static class MigrationBundle
{
    internal const string FileName="SceneTrove.zip",Scope="migration.json",Checksums="SHA256SUMS.txt";
    internal const string Catalog="studio.sqlite",Receipt="receipt.json",Attachment="MigrationSummary.json";
    internal const long Limit=256L<<20;
    internal const int MaxMembers=2043;
    static ReadFailure Invalid()=>new("invalid_archive");
    static string Header(long bytes,string digest,string name)
    {
        if(bytes is <=0 or >Limit || digest is not {Length:64} || !digest.All(char.IsAsciiHexDigit) ||
            !ArchiveFiles.Key(name))throw Invalid();
        return digest.ToLowerInvariant()+"  "+name+"\n";
    }

    static IEnumerable<SnapshotPart> Entries(MoveDocument doc)=>
        doc.Snapshot.Select(p=>p with {Name="Snapshot/"+p.Name}).Concat(
            doc.Selection.Files.Select(f=>new SnapshotPart("Files/"+f.Name,f.Bytes,f.Sha256)));

    internal static byte[] Encode(MoveDocument doc)=>JsonSerializer.SerializeToUtf8Bytes(doc,LibraryBackup.Json);

    internal static MoveSummary Summary(MoveDocument doc)=>new(doc.Selection.LibraryId,doc.CatalogRevision,
        doc.Sources.Length,doc.Sources.Count(s=>!s.Online),doc.Sources.Sum(s=>(long)s.Registered-s.Included),
        doc.Snapshot.Sum(p=>p.Bytes));

    static byte[] Sums(MoveDocument doc,byte[] manifest)
    {
        var records=Entries(doc).Append(new(Scope,manifest.Length,Hash(manifest)));
        return Encoding.UTF8.GetBytes(string.Concat(records.OrderBy(p=>p.Name,StringComparer.Ordinal)
            .Select(p=>Header(p.Bytes,p.Sha256,p.Name))));
    }

    static void Check(MoveDocument doc)
    {
        if(doc.Version!=1 || !long.TryParse(doc.CatalogRevision,out var revision) || revision<1 || doc.Sequence<0 ||
            doc.Sources.Length is 0 or >4096 || doc.Sources.Any(s=>s==null || !Guid.TryParseExact(s.SourceId,"N",out _) ||
                s.Registered<0 || s.Included<0 || s.Included>s.Registered || !s.Online && s.Included>0 ||
                s.OmittedKeys.Length!=s.Registered-s.Included || s.OmittedKeys.Any(k=>!ArchiveFiles.Key(k)) ||
                s.OmittedKeys.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=s.OmittedKeys.Length) ||
            doc.Sources.Select(s=>s.SourceId).Distinct().Count()!=doc.Sources.Length ||
            doc.Snapshot.Length is <2 or >3 || doc.Snapshot.Any(s=>s==null) ||
            !doc.Snapshot.Select(p=>p.Name).SequenceEqual(doc.Snapshot.Length==2?[Catalog,Receipt]:new[]{Catalog,Receipt,Attachment}))
            throw Invalid();
        Validate(doc.Selection);
        var members=doc.Selection.Files.Select(f=>f.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if(doc.Sources.Any(s=>s.OmittedKeys.Any(k=>members.Contains(s.SourceId+"/"+k))))throw Invalid();
        if(doc.Selection.Files.Length>MaxMembers || doc.Sources.Sum(s=>(long)s.Included)!=doc.Selection.Files.Length ||
            doc.Sources.Any(s=>s.Included!=doc.Selection.Files.Count(f=>f.Name.StartsWith(s.SourceId+"/",StringComparison.Ordinal))))
            throw Invalid();
        if(doc.Snapshot[1].Bytes>4096 || doc.Snapshot.Length==3 && doc.Snapshot[2].Bytes>16<<20)throw Invalid();
        if(Entries(doc).Any(p=>p.Bytes is <=0 or >Limit) || Entries(doc).Sum(p=>p.Bytes)>Limit)throw Invalid();
    }

    static async Task PutAsync(ZipArchive zip,string key,byte[] data,CancellationToken ct)
    {
        var entry=zip.CreateEntry(key,CompressionLevel.NoCompression);
        entry.ExternalAttributes=0;
        await using var stream=entry.Open();
        await stream.WriteAsync(data,ct);
    }

    internal static async Task CreateAsync(FileStream destination,MoveDocument doc,ArchiveFiles.Folder snapshot,
        Dictionary<string,ArchiveSource> inputs,CancellationToken ct)
    {
        Check(doc);
        var manifest=Encode(doc);
        var checks=Sums(doc,manifest);
        if(manifest.Length>4<<20 || checks.Length>4<<20 || Entries(doc).Sum(p=>p.Bytes+
            2L*Encoding.UTF8.GetByteCount(p.Name)+128)+manifest.Length+checks.Length+1024>Limit)
            throw new ReadFailure("over_budget");
        using(var zip=new ZipArchive(destination,ZipArchiveMode.Create,true,Encoding.UTF8))
        {
            await PutAsync(zip,Scope,manifest,ct);
            await PutAsync(zip,Checksums,checks,ct);
            foreach(var member in Entries(doc))
            {
                ct.ThrowIfCancellationRequested();
                bool asset=member.Name.StartsWith("Files/",StringComparison.Ordinal);
                var source=asset?inputs[member.Name[6..]]:null;
                using var selected=source==null?null:new ArchiveFiles.Folder(source.Root.Path);
                if(selected!=null && selected.Identity.Value!=source!.Root.Identity)throw new ReadFailure("source_changed");
                await using var input=asset?selected!.Open(source!.File.Key):snapshot.Open(member.Name[9..]);
                var entry=zip.CreateEntry(member.Name,CompressionLevel.NoCompression);
                entry.ExternalAttributes=0;
                await using var stream=entry.Open();
                await ArchiveFiles.CopyAsync(input,stream,member.Bytes,member.Sha256,ct);
            }
        }
        destination.Flush(true);
        if(destination.Length>Limit)throw new ReadFailure("over_budget");
    }

    internal static async Task<(MoveDocument Document,long Bytes)> VerifyAsync(CheckedZip zip,
        ArchiveFiles.Folder? output,CancellationToken ct)
    {
        var manifest=await zip.SmallAsync(Scope,4<<20,ct);
        MoveDocument doc;
        try
        {
            doc=JsonSerializer.Deserialize<MoveDocument>(manifest,LibraryBackup.Json)??throw Invalid();
            Check(doc);
        }
        catch(Exception e) when(e is JsonException or ArgumentException or OverflowException or NullReferenceException)
        {throw Invalid();}
        var sums=await zip.SmallAsync(Checksums,4<<20,ct);
        if(!Encode(doc).SequenceEqual(manifest) || !Sums(doc,manifest).SequenceEqual(sums))throw Invalid();
        var members=Entries(doc).ToArray();
        if(zip.EntryCount!=members.Length+2 || !members.Select(p=>p.Name).Append(Scope).Append(Checksums)
            .ToHashSet(StringComparer.Ordinal).SetEquals(zip.Keys))throw Invalid();
        foreach(var item in members)
        {
            ct.ThrowIfCancellationRequested();
            if(zip.Length(item.Name)!=item.Bytes)throw Invalid();
            var name=item.Name switch
            {
                "Snapshot/studio.sqlite"=>"LibraryData/Catalog/studio.sqlite",
                "Snapshot/receipt.json"=>"receipt.json",
                "Snapshot/MigrationSummary.json"=>"LibraryData/MigrationSummary.json",
                _ when item.Name.StartsWith("Files/",StringComparison.Ordinal)=>item.Name,
                _=>throw Invalid()
            };
            await using var file=output?.Create(name);
            var proof=await zip.ReadAsync(item.Name,file,ct);
            if(proof.Size!=item.Bytes || proof.Hash!=item.Sha256)throw new ReadFailure("archive_changed");
        }
        return (doc,members.Sum(p=>p.Bytes));
    }

    internal static async Task<string> DigestAsync(FileStream stream,CancellationToken ct)
    {
        if(stream.Length is <22 or >Limit)throw Invalid();
        stream.Position=0;
        var hash=Convert.ToHexStringLower(await SHA256.HashDataAsync(stream,ct));
        stream.Position=0;
        return hash;
    }
}
