#pragma once

// Private to the editor module. A journal can identify an operation. It cannot authorize a write.
// Verify package files, in-memory objects and input rights before reusing any entry.
namespace SceneTroveExchange
{
using FEntry = TSharedPtr<FJsonObject>;

static FString Project()
{
    FString File=FPaths::ConvertRelativePathToFull(FPaths::GetProjectFilePath());
    FPaths::NormalizeFilename(File);
    FPaths::CollapseRelativeDirectories(File);
    return File;
}

static FString Journal()
{
    // Keep the journal with this project, even when UE redirects the process profile.
    return FPaths::GetPath(Project())/TEXT("Saved/SceneTrove");
}

static FString Instance()
{
    return FApp::GetInstanceId().ToString(EGuidFormats::Digits).ToLower();
}

struct FWriteLease
{
    HANDLE Gate=INVALID_HANDLE_VALUE;
    FWriteLease()
    {
        if(!PlainFile(Project()) || !PlainFile(FPaths::ProjectContentDir()) ||
            !IFileManager::Get().MakeDirectory(*FPaths::GetPath(Journal()),true) || !PlainFile(FPaths::GetPath(Journal())) ||
            !IFileManager::Get().MakeDirectory(*Journal(),true) ||
            !PlainFile(Journal()))return;
        FString Path=Journal()/TEXT("exchange.lock");
        if(FPaths::FileExists(Path) && !PlainFile(Path))return;
        Gate=CreateFileW(*Path,GENERIC_READ,0,nullptr,OPEN_ALWAYS,FILE_ATTRIBUTE_NORMAL|FILE_FLAG_OPEN_REPARSE_POINT,nullptr);
    }
    ~FWriteLease(){if(Gate!=INVALID_HANDLE_VALUE)CloseHandle(Gate);}
    FWriteLease(const FWriteLease&)=delete;
    FWriteLease& operator=(const FWriteLease&)=delete;
    explicit operator bool() const{return Gate!=INVALID_HANDLE_VALUE;}
};

static bool Match(const FEntry& Row,const TCHAR* Field,const FString& Expected)
{
    FString Found;
    return Row && !Expected.IsEmpty() && Row->TryGetStringField(Field,Found) && Found==Expected;
}

static bool Row(const FEntry& Data,const TCHAR* Key,FEntry& Result)
{
    const FEntry* Found=nullptr;
    if(!Data || !Data->TryGetObjectField(Key,Found) || !Found || !Found->IsValid())return false;
    Result=*Found;
    return true;
}

static bool EqualSource(const FEntry& A,const FEntry& B)
{
    if(!Reference(A,TEXT("")) || !Reference(B,TEXT("")))return false;
    for(const TCHAR* K:{TEXT("LibraryId"),TEXT("AssetId"),TEXT("Revision")})
        if(!Match(A,K,B->GetStringField(K)))return false;
    return true;
}

static bool SamePlan(const FPlan& A,const FPlan& B)
{
    return A.Folder==B.Folder && A.MeshName==B.MeshName && A.TextureName==B.TextureName &&
        A.MaterialName==B.MaterialName && A.MeshHash==B.MeshHash && A.TextureHash==B.TextureHash &&
        A.MeshRights==B.MeshRights && A.TextureRights==B.TextureRights &&
        EqualSource(A.MeshReference,B.MeshReference) && EqualSource(A.TextureReference,B.TextureReference);
}

static TSharedRef<FJsonObject> Member(const FString& Name,const FString& Sha,const FString& Rights,const FEntry& Asset)
{
    auto Data=MakeShared<FJsonObject>();
    Data->SetStringField(TEXT("name"),Name);
    Data->SetStringField(TEXT("sha256"),Sha);
    Data->SetStringField(TEXT("rights"),Rights);
    Data->SetObjectField(TEXT("asset"),Asset);
    return Data;
}

static TSharedRef<FJsonObject> Intent(const FPlan& Task,const FString& Creator)
{
    auto Data=MakeShared<FJsonObject>();
    Data->SetNumberField(TEXT("version"),1);
    Data->SetStringField(TEXT("host"),TEXT("ue"));
    Data->SetStringField(TEXT("host_version"),FEngineVersion::Current().ToString(EVersionComponent::Patch));
    Data->SetStringField(TEXT("operation"),Task.Operation);
    Data->SetStringField(TEXT("owner"),Creator);
    Data->SetStringField(TEXT("manifest"),Task.ArchiveDigest);
    Data->SetStringField(TEXT("target"),Project());
    Data->SetStringField(TEXT("descriptor"),FileHash(Project()));
    Data->SetStringField(TEXT("createdBy"),Instance());
    Data->SetStringField(TEXT("folder"),Task.Folder);
    Data->SetObjectField(TEXT("mesh"),Member(Task.MeshName,Task.MeshHash,Task.MeshRights,Task.MeshReference));
    Data->SetObjectField(TEXT("texture"),Member(Task.TextureName,Task.TextureHash,Task.TextureRights,Task.TextureReference));
    Data->SetStringField(TEXT("material"),Task.MaterialName);
    return Data;
}

static bool ReadMember(const FEntry& Record,const TCHAR* Key,FString& Name,FString& Sha,FString& Rights,FEntry& Asset)
{
    FEntry Item;
    return Row(Record,Key,Item) && Item->TryGetStringField(TEXT("name"),Name) && Simple(Name) &&
        Item->TryGetStringField(TEXT("sha256"),Sha) && Digest(Sha) &&
        Item->TryGetStringField(TEXT("rights"),Rights) && Digest(Rights) &&
        Row(Item,TEXT("asset"),Asset) && Reference(Asset,TEXT(""));
}

static bool ReadSaved(const FEntry& Data,FPlan& Task,FString& Creator)
{
    int32 Version=0;
    FString Session;
    if(!Data || !Data->TryGetNumberField(TEXT("version"),Version) || Version!=1 ||
        !Match(Data,TEXT("host"),TEXT("ue")) || !Match(Data,TEXT("host_version"),TEXT("5.9.0")) ||
        !Match(Data,TEXT("target"),Project()) || !Match(Data,TEXT("descriptor"),FileHash(Project())) ||
        !Data->TryGetStringField(TEXT("operation"),Task.Operation) || !Identifier(Task.Operation) ||
        !Data->TryGetStringField(TEXT("manifest"),Task.ArchiveDigest) || !Digest(Task.ArchiveDigest) ||
        !Data->TryGetStringField(TEXT("owner"),Creator) || !Identifier(Creator) ||
        !Data->TryGetStringField(TEXT("createdBy"),Session) || !Identifier(Session) ||
        !ReadMember(Data,TEXT("mesh"),Task.MeshName,Task.MeshHash,Task.MeshRights,Task.MeshReference) ||
        !ReadMember(Data,TEXT("texture"),Task.TextureName,Task.TextureHash,Task.TextureRights,Task.TextureReference) ||
        !Reference(Task.TextureReference,Task.MeshReference->GetStringField(TEXT("LibraryId"))) ||
        Match(Task.TextureReference,TEXT("AssetId"),Task.MeshReference->GetStringField(TEXT("AssetId"))))return false;
    Task.MaterialName=TEXT("M_")+Task.MeshName;
    Task.Folder=TEXT("/Game/ST_")+Task.MeshHash.Left(12)+Task.TextureHash.Left(12);
    return Match(Data,TEXT("material"),Task.MaterialName) && Simple(Task.MaterialName) &&
        !Task.TextureName.Equals(Task.MeshName,ESearchCase::IgnoreCase) &&
        !Task.TextureName.Equals(Task.MaterialName,ESearchCase::IgnoreCase) && Match(Data,TEXT("folder"),Task.Folder);
}

static bool Intact(const FPlan& Task,const FEntry& Data)
{
    FEntry Packages;
    if(!Row(Data,TEXT("packages"),Packages) || Packages->Values.Num()!=3)return false;
    for(const FString& Name:{Task.MeshName,Task.MaterialName,Task.TextureName})
    {
        const FString File=PackageFile(Task.Folder/Name);
        if(!PlainFile(File) || !Match(Packages,*Name,FileHash(File)))return false;
    }
    return true;
}

static FString IndexFile(const FPlan& Task)
{
    return Journal()/(Task.Folder.RightChop(6)+TEXT(".json"));
}

static bool ConfirmOwner(const FPlan& Task,const FString& Creator)
{
    const auto Index=ReadJson(IndexFile(Task));
    FPlan Original;
    FString Owner;
    return ReadSaved(Index,Original,Owner) && Owner==Creator && Original.Operation==Creator &&
        SamePlan(Original,Task) && Intact(Original,Index);
}

static UStaticMesh* Recorded(const FString& Operation,FPlan& Task,FEntry& Saved)
{
    if(!Identifier(Operation))return nullptr;
    FString Owner;
    Saved=ReadJson(Journal()/Operation/TEXT("saved.json"));
    if(!ReadSaved(Saved,Task,Owner) || !Match(Saved,TEXT("event"),TEXT("saved")) || Task.Operation!=Operation ||
        !Intact(Task,Saved) || !ConfirmOwner(Task,Owner))return nullptr;
    return Task.Resolve();
}

static bool ReceiveApproved(const FPlan& Approved,bool FreshTarget)
{
    FWriteLease Lease;
    FPlan Task;
    if(!Lease || !Identifier(Instance()) || !Digest(FileHash(Project())) || !ReadArchive(Approved.Archive,Task) ||
        Task.Operation!=Approved.Operation || Task.ArchiveDigest!=Approved.ArchiveDigest ||
        !SamePlan(Task,Approved) || FreshTarget!=Task.CanCreate())return Refused(TEXT("receive-1"));
    const FString Log=Journal()/Task.Operation;
    if(FPaths::DirectoryExists(Log))
    {
        // A missing receipt is an unresolved action. Neither replay nor complete it on a guess.
        FPlan Existing;
        FEntry Saved;
        UStaticMesh* Object=Recorded(Task.Operation,Existing,Saved);
        if(!Object || Existing.ArchiveDigest!=Task.ArchiveDigest || !SamePlan(Task,Existing))return Refused(TEXT("receive-2"));
        Browser().SyncBrowserToAssets(TArray<UObject*>{Object});
        return true;
    }
    FString Owner=Task.Operation;
    if(FreshTarget)
    {
        if(FPaths::FileExists(IndexFile(Task)) ||
            FPaths::DirectoryExists(FPaths::GetPath(PackageFile(Task.Folder/Task.MeshName))))return Refused(TEXT("receive-3"));
    }
    else
    {
        FPlan Prior;
        if(!ReadSaved(ReadJson(IndexFile(Task)),Prior,Owner) || !SamePlan(Prior,Task) ||
            !ConfirmOwner(Task,Owner) || !Task.Resolve())return Refused(TEXT("receive-4"));
    }
    auto Data=Intent(Task,Owner);
    if(!IFileManager::Get().MakeDirectory(*Log,false) || !PlainFile(Log) ||
        !SaveNew(Log/TEXT("intent.json"),Data) || !Match(Data,TEXT("descriptor"),FileHash(Project())))return Refused(TEXT("receive-5"));
    if(FreshTarget && !Task.Create())return Refused(TEXT("receive-6"));
    if(!Task.Valid() || !Task.Resolve() || !Match(Data,TEXT("descriptor"),FileHash(Project())))return Refused(TEXT("receive-7"));
    auto Packages=MakeShared<FJsonObject>();
    for(const FString& Name:{Task.MeshName,Task.MaterialName,Task.TextureName})
    {
        const FString File=PackageFile(Task.Folder/Name);
        if(!PlainFile(File))return Refused(TEXT("receive-8"));
        const FString Hash=FileHash(File);
        if(!Digest(Hash))return Refused(TEXT("receive-9"));
        Packages->SetStringField(Name,Hash);
    }
    Data->SetObjectField(TEXT("packages"),Packages);
    Data->SetStringField(TEXT("event"),TEXT("saved"));
    if((FreshTarget && !SaveNew(IndexFile(Task),Data)) || !ConfirmOwner(Task,Owner) ||
        !SaveNew(Log/TEXT("saved.json"),Data))return Refused(TEXT("receive-10"));
    FPlan Final;
    FEntry Proof;
    UStaticMesh* Actual=Recorded(Task.Operation,Final,Proof);
    if(!Actual || !SamePlan(Task,Final) || Final.ArchiveDigest!=Task.ArchiveDigest)return Refused(TEXT("receive-11"));
    Browser().SyncBrowserToAssets(TArray<UObject*>{Actual});
    return true;
}

static bool VerifyAfterRestart(const FString& Operation)
{
    FWriteLease Lease;
    FPlan Task;
    FEntry Saved;
    if(!Lease || !Identifier(Instance()))return false;
    auto* Mesh=Recorded(Operation,Task,Saved);
    if(!Mesh || Match(Saved,TEXT("createdBy"),Instance()))return false;
    const FString Report=Journal()/Operation/TEXT("reopened.json");
    if(!FPaths::FileExists(Report))
    {
        Saved->SetStringField(TEXT("event"),TEXT("reopened"));
        Saved->SetStringField(TEXT("observedBy"),Instance());
        Saved->SetNumberField(TEXT("verified_utc"),static_cast<double>(FDateTime::UtcNow().ToUnixTimestamp()));
        if(!SaveNew(Report,Saved.ToSharedRef()))return false;
    }
    auto Data=ReadJson(Report);
    FPlan Verified;
    FString Creator,Seen;
    if(!ReadSaved(Data,Verified,Creator) || !Match(Data,TEXT("event"),TEXT("reopened")) ||
        !Match(Saved,TEXT("owner"),Creator) || !Match(Saved,TEXT("createdBy"),Data->GetStringField(TEXT("createdBy"))) ||
        !Data->TryGetStringField(TEXT("observedBy"),Seen) || !Identifier(Seen) || Match(Data,TEXT("createdBy"),Seen) ||
        Verified.Operation!=Task.Operation || Verified.ArchiveDigest!=Task.ArchiveDigest ||
        !SamePlan(Verified,Task) || !Intact(Verified,Data))return false;
    Browser().SyncBrowserToAssets(TArray<UObject*>{Mesh});
    return true;
}

static bool LocalDependencies(const FPlan& Task)
{
    auto* Registry=IAssetRegistry::Get();
    if(!Registry)return false;
    Registry->ScanPathsSynchronous({Task.Folder},true);
    Registry->WaitForCompletion();
    const FName Mesh(*(Task.Folder/Task.MeshName)),Material(*(Task.Folder/Task.MaterialName)),Texture(*(Task.Folder/Task.TextureName));
    for(const FName Key:{Mesh,Material,Texture})
    {
        TArray<FName> Links;
        if(!Registry->GetDependencies(Key,Links) || (Key==Mesh && !Links.Contains(Material)) ||
            (Key==Material && !Links.Contains(Texture)))return false;
        for(const auto& Ref:Links)
        {
            const FString Name=Ref.ToString();
            if(!Name.StartsWith(TEXT("/Script/")) && !Name.StartsWith(TEXT("/Engine/")) &&
                Ref!=Texture && Ref!=Material && Ref!=Mesh)return false;
        }
    }
    return true;
}

// Explicitly selected resources only. Preserve /Game paths, dependency closure and bytes.
// Publish to a fresh local outbox. Importing a copy into a library is a separate confirmed action.
static bool ReturnSelected(const FString& Operation)
{
    FWriteLease Lease;
    FPlan Task;
    FEntry Saved;
    if(!Lease)return Refused(TEXT("return-1"));
    auto* Mesh=Recorded(Operation,Task,Saved);
    if(!Mesh || !LocalDependencies(Task))return Refused(TEXT("return-2"));
    TArray<FAssetData> Selected;
    Browser().GetSelectedAssets(Selected);
    if(Selected.IsEmpty() || Selected.Num()>3)return Refused(TEXT("return-3"));
    bool HasMesh=false;
    for(const FAssetData& Item:Selected)
    {
        const FString Name=Item.PackageName.ToString();
        if(Name==Task.Folder/Task.MeshName)HasMesh=true;
        else if(Name!=Task.Folder/Task.MaterialName && Name!=Task.Folder/Task.TextureName)return Refused(TEXT("return-4"));
    }
    if(!HasMesh)return Refused(TEXT("return-5"));
    const FString Root=Journal()/Operation;
    const FString Target=Root/TEXT("Returned");
    const FString Temp=Root/TEXT("Returning");
    const FString Sub=TEXT("Content/")+Task.Folder.RightChop(6);
    if(FPaths::DirectoryExists(Temp) || FPaths::DirectoryExists(Target) ||
        !IFileManager::Get().MakeDirectory(*(Temp/Sub),true) || !PlainFile(Temp/Sub))return Refused(TEXT("return-6"));
    for(const FString& Name:{Task.MeshName,Task.MaterialName,Task.TextureName})
    {
        const FString Source=PackageFile(Task.Folder/Name);
        const FString Dest=Temp/Sub/(Name+TEXT(".uasset"));
        if(!PlainFile(Source) || !CopyFileW(*Source,*Dest,true) || !PlainFile(Dest) ||
            !Digest(FileHash(Dest)) || FileHash(Source)!=FileHash(Dest))return Refused(TEXT("return-7"));
    }
    auto Copy=MakeShared<FJsonObject>();
    Copy->SetStringField(TEXT("operation"),Operation);
    Copy->SetStringField(TEXT("mount"),Task.Folder);
    Copy->SetStringField(TEXT("event"),TEXT("returned"));
    Copy->SetObjectField(TEXT("packages"),Saved->GetObjectField(TEXT("packages")));
    return Intact(Task,Saved) && SaveNew(Temp/TEXT("result.json"),Copy) && MoveFileW(*Temp,*Target);
}

namespace Native {static bool Saved(const FString& Id,const FString& Seal,bool Reopen);}

static void ChooseSaved(bool Collect)
{
    if(!IsInGameThread() || IsRunningCommandlet() || FApp::IsUnattended() || !GIsEditor ||
        FPaths::GetProjectFilePath().IsEmpty())return;
    auto* Desktop=FDesktopPlatformModule::Get();
    TArray<FString> Files;
    if(!Desktop || !Desktop->OpenFileDialog(nullptr,TEXT("拾景 · 选择本工程已有的 saved.json / Choose this project's saved.json"),
        Journal(),TEXT("saved.json"),TEXT("SceneTrove|saved.json"),0,Files) || Files.Num()!=1)return;
    FString File=FPaths::ConvertRelativePathToFull(Files[0]);
    const FString Operation=FPaths::GetCleanFilename(FPaths::GetPath(File));
    if(!Collect && Identifier(Operation) && FPaths::IsSamePath(File,Journal()/Operation/TEXT("saved.json")))
    {
        const auto Entry=ReadJson(File);
        const TArray<TSharedPtr<FJsonValue>>* Objects=nullptr;
        if(Entry && Entry->TryGetArrayField(TEXT("packages"),Objects))
        {
            const FString Question=Project()+TEXT("\n")+Operation+TEXT("\n核实原生迁移并定位？ / Verify migrated packages and locate?");
            if(FMessageDialog::Open(EAppMsgType::YesNo,FText::FromString(Question))!=EAppReturnType::Yes)return;
            FWriteLease Guard;
            bool Passed=Guard && Native::Saved(Operation,FString(),true);
            FMessageDialog::Open(EAppMsgType::Ok,FText::FromString(Passed?
                Journal()/Operation/TEXT("reopened.json"):TEXT("核实失败。 / Could not verify the packages.")));
            return;
        }
    }
    FPlan Plan;
    FEntry Data;
    if(!Identifier(Operation) || !FPaths::IsSamePath(File,Journal()/Operation/TEXT("saved.json")) ||
        !Recorded(Operation,Plan,Data))
    {
        FMessageDialog::Open(EAppMsgType::Ok,FText::FromString(TEXT("工程、对象或回执已变化。 / Project, assets or receipt changed.")));
        return;
    }
    const FString Action=Collect?TEXT("确认将选中的网格和材质、贴图复制回库？ / Copy selected mesh with material and texture for return?"):
        TEXT("核实重开并定位？ / Verify this reopened project and locate the asset?");
    const FString Result=Journal()/Operation/(Collect?TEXT("Returned/Content"):TEXT("reopened.json"));
    const FString Review=FString::Printf(TEXT("%s\n%s\n%s\n%s\n%s"),*Project(),*Operation,*Plan.Folder,*Result,*Action);
    if(FMessageDialog::Open(EAppMsgType::YesNo,FText::FromString(Review))!=EAppReturnType::Yes)return;
    bool Ok=Collect?ReturnSelected(Operation):VerifyAfterRestart(Operation);
    FMessageDialog::Open(EAppMsgType::Ok,FText::FromString(Ok?Result:
        TEXT("已停止。请核对工程、选择、会话和回执。 / Stopped. Check the project, selection, session and receipt.")));
}

static void ChooseVerify(){ChooseSaved(false);}
static void ChooseReturn(){ChooseSaved(true);}
static FAutoConsoleCommand VerifySaved(TEXT("SceneTrove.Verify"),TEXT("Verify the actual saved objects after restart."),FConsoleCommandDelegate::CreateStatic(&ChooseVerify));
static FAutoConsoleCommand PrepareReturn(TEXT("SceneTrove.Return"),TEXT("Prepare a new native asset copy for collection."),FConsoleCommandDelegate::CreateStatic(&ChooseReturn));
}
