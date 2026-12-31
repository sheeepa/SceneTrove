using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;
using SceneTrove.Modules.Catalog.Contracts;

namespace SceneTrove.UseCases;

public sealed partial class AuthorizedReads
{
    async Task<ReadReply> AcrossAsync(ReadCall call,CatalogStamp stamp,CatalogPack[] allowed,CancellationToken ct)
    {
        if(comparison==null || comparison.Library!=stamp.LibraryId ||
            call.Mode=="deep" && !deepReview)throw new ReadFailure("not_available");
        var all=await catalog.PacksAsync(ct);
        if(!scope.Allowed.SetEquals(all.Items.Select(p=>p.Key)))throw new ReadFailure("not_available");
        if(call.Limit is <1 or >24 || call.PackIds!=null ||
            call!=new ReadCall("search_assets",call.Query,call.Mode,null,call.Kind,call.MaxHeightMm,
                call.Without,call.Cursor,call.Limit,Action:"across",MaxWidthMm:call.MaxWidthMm,
                MainColor:call.MainColor,FileFormat:call.FileFormat))
            throw new ReadFailure("invalid_input");
        var query=Restrict(call with {Action=null},allowed,handles.Pack);
        var input=new LibraryQuery(query.Query,query.Mode,query.Without,Kind:query.Kind,
            MaxHeightMm:query.MaxHeightMm,FoldCopies:true,MaxWidthMm:query.MaxWidthMm,
            FileFormat:query.FileFormat,MainColor:query.MainColor);
        await snapshot.FinishAsync(stamp,ct);
        var page=await comparison.Search(input,call.Cursor,call.Limit??8,ct);
        var rows=page.Items.Select(hit=>new
        {
            origin=hit.Asset.LibraryId==stamp.LibraryId?"current":"secondary",name=Label(hit.Name),
            kind=Label(hit.Kind),height_mm=hit.HeightMm,width_mm=hit.WidthMm,format=Label(hit.FileFormat),
            main_color=Label(hit.MainColor),copies=hit.Copies,match_group=hit.Group??"literal",
            matched_view=hit.View,rank=hit.Rank
        }).ToArray();
        return Data(new {read_only=true,matches=rows,total=page.Total,references=page.RawTotal,unknown=page.Unknown,
            partial=page.Partial,refined=page.Refined,next_cursor=page.Cursor});
    }
}
