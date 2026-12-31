using SceneTrove.Contracts;

namespace SceneTrove.Presentation;

// One per opened library, shared across its windows. Never runs an installer
// from an asset folder. Only an explicit agreement or repair requests activation.
public sealed class SmartEdition(ISmartPreferences preferences,IComponents components,IModelAccess access,IPackDownloads? downloads=null)
{
    internal AutomaticIndex Index {get;}=new();
    public SmartOptions Options {get;private set;}=new();
    public bool Accepted=>Options.Consent==SmartConsent.Enabled;
    public bool Ask=>Options.Consent==SmartConsent.Ask;
    public bool Busy {get;private set;}
    public LocalPack Search=>components.ListPacks().Single(p=>p.Role=="Search");
    public long RequiredBytes=>Search.Status is PackStatus.Missing or PackStatus.Damaged?Search.Bytes:0;
    public bool Approved(string role)=>Accepted && role switch{
        "Search"=>true,"Caption"=>Options.Caption,"Accelerator"=>Options.Accelerator,_=>false
    };
    public PackFile? FindLocal(string role)=>(preferences as IPackFiles)?.FindLocal(role);
    public PackFile Previous(string role,string library)=>(preferences as IPackFiles)?.Previous(role,library)??throw new InvalidDataException();
    public PackFile Identify(string path)=>(preferences as IPackFiles)?.Identify(path)??throw new InvalidDataException();
    public DownloadPlan? Plan(string role,string region)
    {
        try {return downloads?.Plan(role,region);}
        catch(Exception e) when(e is IOException or InvalidDataException or ArgumentException or UnauthorizedAccessException)
        {return null;}
    }
    public Task<PackFile> AcquireAsync(DownloadPlan request,IProgress<TransferProgress> progress,CancellationToken token)
    {
        if(downloads==null || request.Hosts.Length==0 || !request.EnoughSpace || Busy ||
           request.Role!="Search" && !Accepted)throw new InvalidDataException();
        return downloads.FetchAsync(request,progress,token);
    }
    public Task<long> ClearCacheAsync(string role,CancellationToken token)=>
        downloads?.ClearAsync(role,token)??throw new InvalidDataException();

    public bool PreferenceError {get;private set;}
    public bool EditorBusy()=>preferences.EditorBusy();
    public string[] Documents()=>preferences.Documents();
    public string Document(string name)=>preferences.Document(name);

    public async Task InitializeAsync(CancellationToken token)
    {
        try{Options=preferences.Read();}
        catch(Exception e) when(e is IOException or UnauthorizedAccessException or InvalidDataException
            or ArgumentException)
        {
            PreferenceError=true;
            Options=new();
        }
        await access.UseProvidersAsync(Options.Grant,token);
    }

    public void ChooseBasic()
    {
        if(Busy || Accepted)throw new InvalidOperationException();
        Update(Options with{Consent=SmartConsent.Basic});
    }
    public void Update(SmartOptions value)
    {
        if(value.Consent!=Options.Consent && value.Consent!=SmartConsent.Basic ||
            value.Caption!=Options.Caption || value.Accelerator!=Options.Accelerator)
            throw new InvalidOperationException();
        Options=value;
        try{preferences.Save(value);PreferenceError=false;}
        catch(Exception e) when(e is IOException or UnauthorizedAccessException or InvalidDataException
            or ArgumentException){PreferenceError=true;}
    }
    public async Task AgreeAsync(IProgress<SetupProgress> progress,CancellationToken token,string? archive=null,bool copy=false)
    {
        if(Busy)throw new InvalidOperationException();
        Busy=true;
        try
        {
            token.ThrowIfCancellationRequested();
            var item=Search;
            var reporter=new ProgressRelay(progress,item);
            Task Install()=>components.UpdatePackAsync(new("Search",copy?PackAction.Copy:PackAction.Install,
                archive??preferences.BundledArchive("Search")),reporter,token);
            if(item.Status is PackStatus.Registered or PackStatus.Disabled)
            {
                // Reuse after a complete check, even if no archive is present.
                var verb=item.Status==PackStatus.Registered?PackAction.Verify:PackAction.Enable;
                try {await components.UpdatePackAsync(new("Search",verb),reporter,token);}
                catch(InvalidDataException){await Install();}
                catch(IOException) when(archive!=null){await Install();}
            }
            else await Install();
            token.ThrowIfCancellationRequested();
            if(Search is not {Status:PackStatus.Registered,DependenciesReady:true})throw new InvalidDataException();
            var enabled=Options with{Consent=SmartConsent.Enabled,Recipe=1,Caption=false,Accelerator=false,PendingCpu=null};
            preferences.Save(enabled);
            Options=enabled;
            PreferenceError=false;
        }
        finally{Busy=false;}
    }

    internal void RecordChoice(string role,bool enabled)
    {
        if(!Accepted || Busy)throw new InvalidOperationException();
        var changed=role switch{
            "Search"=>enabled?Options:Options with{Recipe=1,Caption=false,Accelerator=false},
            "Caption"=>Options with{Caption=enabled,Recipe=enabled?Options.Recipe|16:Options.Recipe&~16},
            "Accelerator"=>Options with{Accelerator=enabled,Recipe=Options.Recipe&~32},
            _=>throw new InvalidOperationException()
        };
        changed=changed with{PendingCpu=null};
        preferences.Save(changed);
        Options=changed;
        PreferenceError=false;
    }
    public Task ActivateAsync(CancellationToken token,bool reload=false)=>
        access.UseProvidersAsync(Options.Grant,token,reload);

    sealed class ProgressRelay(IProgress<SetupProgress> progress,LocalPack item):IProgress<ComponentProgress>
    {
        long threshold;
        string phase="";
        public void Report(ComponentProgress value)
        {
            if(phase!=value.Phase){phase=value.Phase;threshold=0;}
            if(value.Done<threshold && value.Done<value.Total)return;
            threshold=value.Done+4*1024*1024;
            progress.Report(new(item.Role,value.Phase,value.Done,value.Total));
        }
    }
}
