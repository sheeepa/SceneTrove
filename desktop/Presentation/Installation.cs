using SceneTrove.Contracts;
namespace SceneTrove.Presentation;

public sealed class Installation(IInstallation service,IStartMenu? menu=null)
{
    public string Version => service.Version;
    public bool SupportsMenu=>menu!=null;
    public MenuOutcome Menu {get;private set;}
    public string Target(string parent)=>Path.Combine(parent,"拾景-"+Version);
    public bool Busy{get;private set;}
    public InstallationRequest? Pending{get;private set;}
    public InstallationResult? Completed{get;private set;}
    public string? Error{get;private set;}

    public void Reset()
    {
        if(Busy)return;
        Pending=null;Error=null;Completed=null;
    }
    public void Review(InstallationRequest request)
    {
        if(Busy)return;
        Reset();
        if(!Path.IsPathFullyQualified(request.Parent) ||
            request.Task is InstallationTask.CopyLibrary or InstallationTask.RestoreBackup &&
            (request.Source==null || !Path.IsPathFullyQualified(request.Source)))
        {
            Error=TextOf("请先选择完整的本机目录。");return;
        }
        Pending=request;
    }
    public async Task ApplyAsync(InstallationRequest request,bool addShortcut=false)
    {
        if(Busy)return;
        if(Pending!=request){Reset();Error=TextOf("选择已更改，请重新核对。");return;}
        Pending=null;Busy=true;
        try
        {
            Completed=await service.ApplyAsync(request);
            if(menu!=null && (Completed.Removed || addShortcut))
            {
                // Shell integration is optional. Never repeat an already committed install.
                try{Menu=menu.Apply(Completed,Version);}
                catch(Exception){Menu=MenuOutcome.CheckManually;}
            }
        }
        catch(IOException e){Error=e.Message;}
        catch(Exception){Error=TextOf("操作未完成。请关闭拾景，核对资料目录与可用空间，保留现有文件。");}
        finally{Busy=false;}
    }
}
