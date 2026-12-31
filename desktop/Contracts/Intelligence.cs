namespace SceneTrove.Contracts;

// Scoped to this account, library and edition. Contains no query, model path or asset information.
public enum SmartConsent { Ask, Basic, Enabled }
public sealed record SmartOptions(SmartConsent Consent=SmartConsent.Ask,bool Descriptions=true,
    string Ranking="fast",bool Automatic=true,int Recipe=1,int? PendingCpu=null,
    bool Caption=false,bool Accelerator=false)
{
    public bool Permits(int code)=>Consent==SmartConsent.Enabled && code is 1 or 17 or 33 or 49 &&
        ((code&16)==0 || Caption) && ((code&32)==0 || Accelerator);
    public ModelGrant Grant=>Consent==SmartConsent.Enabled?new(true,Caption,Accelerator):default;
}

public readonly record struct ModelGrant(bool Search,bool Caption,bool Accelerator);
public sealed record SetupProgress(string Role,string Stage,long Done,long Total);

public interface ISmartPreferences
{
    SmartOptions Read();
    void Save(SmartOptions selection);
    string BundledArchive(string role);
    string[] Documents();
    string Document(string name);
    bool EditorBusy();
}

public interface IModelAccess
{
    // A provider change is an explicit transition on the app's own session.
    Task UseProvidersAsync(ModelGrant grant,CancellationToken token,bool reload=false);
}
