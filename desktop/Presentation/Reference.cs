using SceneTrove.Contracts;

namespace SceneTrove.Presentation;

public sealed partial class Workspace
{
    // Only the active window can re-read a chosen file. History receives the opaque Id alone.
    sealed record Origin(Guid Id,Asset? Source,Func<bool>? Available,Func<CancellationToken,Task<byte[]>>? Read)
    {
        public bool Current=>Available?.Invoke()??true;
        public async Task<bool> ConfirmAsync(CancellationToken token)
        {
            if(!Current)return false;
            if(Read==null)return true;
            try
            {
                var bytes=await Read(token);
                Array.Clear(bytes);
                return Current;
            }
            catch(Exception e) when(e is IOException or UnauthorizedAccessException or InvalidDataException)
            {return false;}
        }
    }
    sealed record LiveReference(PictureReference Grant,long Deadline,Origin Input)
    {
        public bool Valid=>Environment.TickCount64<Deadline && Input.Current;
    }
    LiveReference? picture;
    long preparation;
    public Guid? PictureId=>picture?.Input.Id;
    public string? PictureMode=>picture?.Grant.Mode;
    public Asset? PictureAsset=>picture?.Input.Source;
    public bool SupportsPictures=>CanSearch && (ports?.Pictures ?? client as IReferences) is IReferences && connection.Current!.Capabilities.Contains("referenceSearch");
    public bool HasPicture=>picture!=null;
    public bool NeedsPicture {get;private set;}
    public string? KeptModifier {get;private set;}
    void KeepDraft(string? text,bool expired)
    {
        KeptModifier=text;
        NeedsPicture=expired;
        OnPropertyChanged(nameof(NeedsPicture));
    }
    async Task ReleaseAsync(string token)
    {
        if((ports?.Pictures ?? client as IReferences) is not IReferences api)return;
        using var cts=new CancellationTokenSource(TimeSpan.FromSeconds(2));
        try{await api.ReleaseImageAsync(token,cts.Token);}
        catch(Exception e) when(e is CoreError or HttpRequestException or OperationCanceledException or ObjectDisposedException or InvalidOperationException or IOException)
        { /* Core also invalidates grants at session, generation and expiry boundaries. */ }
    }
    void SetPicture(LiveReference? next)
    {
        var old=picture;
        picture=next;
        if(old!=null)_=ReleaseAsync(old.Grant.Token);
        OnPropertyChanged(nameof(HasPicture));
    }
    void EndPicture()
    {
        ++preparation;
        if(picture!=null)SetPicture(null);
    }
    static Search DropPicture(Search search)=>search with {
        Reference=null,Name="",Mode="raw",Without="",Description=false
    };
    public Task ClearPictureAsync()=>ForgetPictureAsync(Filter,false);
    async Task ForgetPictureAsync(Search requested,bool expired)
    {
        var draft=requested.Name;
        if(Filter.Reference==null){EndPicture();return;}
        if(!expired)RememberLocation();
        EndPicture();
        KeepDraft(draft,expired);
        await SearchAsync(DropPicture(requested),false,keepDraft:true);
        if(NeedsPicture)Notify(TextOf("图片授权已失效，已保留文字。请重新选图。"));
    }

    public Task RefilterPictureAsync(Search requested)=>ReapplyAsync(requested,true,null);

    async Task ReapplyAsync(Search requested,bool remember,string? route)
    {
        var current=picture;
        if(current==null || Filter.Reference!=current.Grant.Token || requested.Reference!=Filter.Reference)
        {
            Notify(TextOf("参考图已变化，请重新选择。"));
            return;
        }
        var input=current.Input;
        var original=Filter;
        var serial=++preparation;
        bool Same()=>picture==current && serial==preparation && Online;
        if(!current.Valid)
        {
            await ForgetPictureAsync(requested,true);
            return;
        }
        string mode=route??current.Grant.Mode;
        if(requested.Name.Length==0 && mode is "split" or "combined")mode="similar";
        else if(requested.Name.Length>0 && mode is not ("split" or "combined"))mode="split";
        bool renew=requested.Name!=original.Name || current.Grant.Mode!=mode ||
            original.Pack!=requested.Pack || !original.SourceIds.SequenceEqual(requested.SourceIds) || original.Folder!=requested.Folder ||
            original.Collection!=requested.Collection || !(original.Ids??[]).SequenceEqual(requested.Ids??[]);
        try
        {
            if(!renew)
            {
                if(!await input.ConfirmAsync(query.Token))throw Expired();
                if(!Same())return;
                if(!current.Valid)throw Expired();
                await SearchAsync(requested with {Description=true},remember);
                return;
            }
            if(input.Source==null && input.Read==null)
            {
                Notify(TextOf("修改要求与本次图片绑定。请点「图搜」重新选择参考图，或先移除图片再用文字查找。"));
                return;
            }
            if(Page is not {} prior)throw Expired();
            // Do not renew after Core has revoked the image or evicted the old list.
            var checkedPage=await NextPageAsync(prior.ListId,prior.Offset,query.Token);
            if(!Same())return;
            if(!Matches(prior,checkedPage,prior.Offset))throw Expired();
            VerifyPicture(checkedPage);
            byte[]? bytes=null;
            try
            {
                if(input.Read!=null)bytes=await input.Read(query.Token);
                if(!Same())return;
                if(!current.Valid)throw Expired();
                await PrepareAsync(input,requested,bytes,mode,requested.Name,remember,serial,default,current);
            }
            finally{if(bytes!=null)Array.Clear(bytes);}
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or InvalidDataException ||
            ex is CoreError {Code:"NotVisible" or "CapabilityDenied" or "ListExpired" or "ScopeChanged" or "ProviderUnavailable"})
        {
            if(Same())await ForgetPictureAsync(requested,true);
        }
        catch(OperationCanceledException) when(!Same()){}
    }
    static CoreError Expired()=>new("ListExpired",TextOf("参考图或索引已变化，请重新选择。"));
    void VerifyPicture(Page page)
    {
        if(Filter.Reference==null)
        {
            if(page.Evidence?.Reference!=null)throw new InvalidDataException(TextOf("参考图已移除。"));
            return;
        }
        if(picture is not {} active || !active.Valid || Filter.Reference!=active.Grant.Token ||
           page.ScopeEpoch!=active.Grant.ScopeEpoch || page.CatalogRev!=active.Grant.CatalogRev ||
           page.IndexRev!=active.Grant.IndexRev ||
           (page.Coverage!="EmptyScope" && !string.Equals(page.Evidence?.Reference,active.Grant.Mode,StringComparison.OrdinalIgnoreCase)))
            throw Expired();
    }
    public Task FindPictureAsync(Search scope,Asset? source,byte[]? data,string mode,string modifier,
        CancellationToken cancel,Func<bool>? available=null,Func<CancellationToken,Task<byte[]>>? read=null)=>
        PrepareAsync(new(Guid.NewGuid(),source,available,read),scope,data,mode,modifier,true,++preparation,cancel,null);

    async Task PrepareAsync(Origin input,Search scope,byte[]? data,string mode,string modifier,bool remember,
        long serial,CancellationToken cancel,LiveReference? prior)
    {
        if(!SupportsPictures || (ports?.Pictures ?? client as IReferences) is not IReferences api)
            throw new CoreError("ProviderUnavailable",TextOf("本机图片搜索组件不可用。"));
        if((data==null)==(input.Source==null) || !input.Current)throw new CoreError("InvalidInput",TextOf("图片不可用。"));
        var session=sessionEpoch;
        var start=epoch;
        using var prepare=CancellationTokenSource.CreateLinkedTokenSource(cancel,query.Token,lifetime.Token);
        var grant=await api.PrepareImageAsync(input.Source,data,mode,modifier,prepare.Token);
        if(sessionEpoch!=session || epoch!=start || serial!=preparation || !Online || prepare.IsCancellationRequested ||
           grant.Token.Length!=64 || grant.Mode!=mode || grant.ExpiresInMs is <=1000 or >300000 ||
           grant.Reused!=(input.Source!=null) || !input.Current || prior!=null && (!prior.Valid ||
           prior.Grant.ScopeEpoch!=grant.ScopeEpoch || prior.Grant.CatalogRev!=grant.CatalogRev ||
           prior.Grant.IndexRev!=grant.IndexRev || prior.Grant.Token==grant.Token))
        {
            await ReleaseAsync(grant.Token);
            if(serial!=preparation || prepare.IsCancellationRequested)throw new OperationCanceledException();
            throw Expired();
        }
        if(remember)RememberLocation();
        SetPicture(new(grant,Environment.TickCount64+grant.ExpiresInMs-1000,input));
        string match=mode is "similar" or "neighbors" && scope.Mode=="deep"?"fast":scope.Mode;
        try
        {
            await SearchAsync(scope with {Description=true,Name=modifier,Reference=grant.Token,Mode=match},
                false,cancel:cancel,explicitPictureReview:remember && match=="deep");
            if(Filter.Reference!=grant.Token || Page==null)throw Expired();
        }
        catch
        {
            if(picture?.Grant.Token==grant.Token && Online && Filter.Reference==grant.Token)
                await ForgetPictureAsync(Filter,true);
            throw;
        }
    }
}
