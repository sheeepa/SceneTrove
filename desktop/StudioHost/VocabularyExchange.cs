using System.Text.Json;
using SceneTrove.ApplicationContracts;
using SceneTrove.Adapters.Platform;
using SceneTrove.Kernel;
using SceneTrove.Modules.Catalog.Contracts;
using SceneTrove.Modules.Metadata.Application;
using SceneTrove.Modules.Metadata.Contracts;

namespace SceneTrove.StudioHost;

internal sealed partial class MetadataExchange
{
    // Vocabulary updates change the interpretation of tags throughout one library.
    // A partial pack grant cannot execute an update or observe a library-wide count.
    static void RequireLibrary(Inventory view,IReadOnlySet<PackKey> packs)
    {
        if(view.Packs.Any(p=>p.Hidden || p.Paused || !packs.Contains(new(p.SourceId,p.Id,p.Generation.ToString()))))
            throw new ReadFailure("not_available");
    }

    public Task<VocabularySnapshot> VocabularyAsync(CancellationToken ct)=>Task.Run(async()=>
    {
        var view=scope.Browsable(ct);
        var terms=session.Documents.ReadVocabulary(view.Stamp);
        var packs=session.Documents.ReadProducts(view.Stamp).Current;
        var book=await session.Documents.ReadMetadataAsync(view.Stamp,ct);
        var index=new VocabularyViews(VocabularyIndex.Active(terms),view,packs,book,ct);
        scope.Verify(view.Stamp,ct);
        return new VocabularySnapshot(terms.Version,index.Items(),terms.Undo!=null);
    },ct);

    public Task<VocabularyPreview> PreviewVocabularyAsync(long version,VocabularyEdit edit,CancellationToken ct,
        string? client=null)
    {
        var request=edit with {Aliases=edit.Aliases?.ToArray()};
        return Task.Run(async()=>
        {
            await gate.WaitAsync(ct);
            try
            {
                pending=null;
                var view=scope.Browsable(ct);
                var current=session.Documents.ReadVocabulary(view.Stamp);
                if(version!=current.Version)throw Stale();
                var book=await session.Documents.ReadMetadataAsync(view.Stamp,ct);
                var packs=session.Documents.ReadProducts(view.Stamp).Current;
                var terms=VocabularyIndex.Active(current);
                var prior=new VocabularyViews(terms,view,packs,book,ct);
                string ticket=Token(),parent="",path="";
                Input? source=null;
                byte[] bytes=[];
                VocabularyBook? next=null;
                VocabularyDelta[] changes;
                int count;
                if(request.Action=="export")
                {
                    bytes=VocabularyFile.Export(prior.All);
                    using var folder=new ArchiveFiles.Folder(request.File??throw new ReadFailure("invalid_input"));
                    parent=folder.Identity.Value;
                    var target=Path.Combine(folder.Name,"Vocabulary-"+ticket);
                    Outside(folder.Name,target);
                    if(Path.Exists(target))throw new ReadFailure("conflict");
                    ArchiveFiles.Space(folder.Name,bytes.Length);
                    path=Path.Combine(target,"Vocabulary.json");
                    changes=prior.Items().Select(t=>new VocabularyDelta(null,t)).ToArray();
                    count=changes.Length;
                }
                else
                {
                    VocabularyTerm[] proposed;
                    if(request.Action=="import")
                    {
                        (source,bytes)=ReadFile(request.File??throw new ReadFailure("invalid_input"));
                        if(source.Format!="json")throw new ReadFailure("invalid_sheet");
                        path=source.Path;
                        proposed=VocabularyFile.Import(bytes,terms);
                    }
                    else if(request.Action=="undo")
                        proposed=current.Undo??throw new ReadFailure("nothing_to_undo");
                    else
                        proposed=VocabularyIndex.Change(terms,prior.All,new(request.Path,request.Category,
                            request.Color,request.Aliases??[],[]),request.Action,request.Target);
                    var updated=new VocabularyViews(proposed,view,packs,book,ct);
                    updated.CheckLinks(book,packs);
                    (count,changes)=prior.Compare(updated);
                    if(changes.Length==0)throw new ReadFailure("no_changes");
                    if(changes.Length>2048)throw new ReadFailure("limit_exceeded");
                    next=new(checked(version+1),view.Stamp.LibraryId,proposed,request.Action=="undo"?null:terms,ticket);
                    var payload=JsonSerializer.SerializeToUtf8Bytes(next);
                    if(payload.Length>MetadataTable.MaxBytes)throw new ReadFailure("limit_exceeded");
                    if(source==null)bytes=payload;
                }
                string digest=Hash(bytes);
                var row=new SheetPreview(ticket,"vocabulary",next!=null,path,count,digest,[],[]);
                scope.Verify(view.Stamp,ct);
                pending=new(row,view.Stamp,book.Version,[],client,parent,bytes,source,null,Expires,next);
                return new VocabularyPreview(ticket,request.Action,path.Length==0?null:path,digest,count,changes);
            }
            finally {gate.Release();}
        },ct);
    }
}
