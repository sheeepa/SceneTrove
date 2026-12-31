#pragma once

// The editor reads the current selection and the on-disk dependency graph.
// A fresh, user-confirmed outbox is independent of the library intake decision.
namespace SceneTroveExchange::Native
{
struct FReturnPlan
{
    FString Descriptor,Operation;
    TArray<FString> Requested;
    TArray<FMember> Rows;
    int64 Total=0;
};

static bool ChosenMeshes(const TArray<FAssetData>& Assets,TArray<FString>& Names)
{
    if(Assets.IsEmpty() || Assets.Num()>64)return false;
    for(const auto& Asset:Assets)
    {
        const FString Mount=Asset.PackageName.ToString();
        if(!SafeMount(Mount) || Asset.AssetClassPath.ToString()!=TEXT("/Script/Engine.StaticMesh") ||
            Asset.AssetName.ToString()!=FPackageName::GetLongPackageAssetName(Mount) || Names.Contains(Mount))return false;
        Names.Add(Mount);
    }
    Names.Sort();
    return true;
}

static bool StandaloneFile(const FString& File)
{
    if(!PlainFile(File))return false;
    const FString Stem=FPaths::ChangeExtension(File,TEXT(""));
    for(auto Suffix:{TEXT(".uexp"),TEXT(".ubulk"),TEXT(".uptnl"),TEXT(".m.ubulk")})
    {
        if(GetFileAttributesW(*WinPath(Stem+Suffix))!=INVALID_FILE_ATTRIBUTES || GetLastError()!=ERROR_FILE_NOT_FOUND)
            return false;
    }
    return true;
}

static bool ReviewSelection(const TArray<FString>& Requested,const FString& Operation,FReturnPlan& Plan)
{
    auto* Registry=IAssetRegistry::Get();
    if(!Registry || !Identifier(Operation) || !PlainFile(Project()) || !PlainFile(FPaths::ProjectContentDir()))return false;
    TArray<FAssetData> Chosen;
    Browser().GetSelectedAssets(Chosen);
    if(!ChosenMeshes(Chosen,Plan.Requested) || Requested!=Plan.Requested)return Refused(TEXT("return-selection"));
    Plan.Operation=Operation;
    Plan.Descriptor=FileHash(Project());
    if(!Digest(Plan.Descriptor) || FPaths::DirectoryExists(Journal()/Operation))return false;
    TArray<FString> Queue=Requested;
    for(int32 I=0;I<Queue.Num();++I)
    {
        FMember Row;
        Row.Mount=Queue[I];
        Row.Name=Row.Mount.RightChop(6)+TEXT(".uasset");
        Row.Source=PackageFile(Row.Mount);
        Row.Selected=Requested.Contains(Row.Mount);
        const UPackage* Active=FindPackage(nullptr,*Row.Mount);
        if((Active && Active->IsDirty()) || !StandaloneFile(Row.Source))return Refused(TEXT("return-unsaved"));
        TArray<uint8> Bytes;
        if(!ReadLocal(Row.Source,Bytes))return false;
        Row.Length=Bytes.Num();
        Plan.Total+=Row.Length;
        if(Plan.Total>(128LL<<20))return Refused(TEXT("return-limit"));
        Row.Sha=ContentHash(Bytes);
        FMemoryReader Input(Bytes,true);
        IAssetRegistry::FLoadPackageRegistryData Data(true);
        Registry->LoadPackageRegistryData(Input,Data);
        if(Input.IsError() || Data.Data.Num()!=1 || Data.Data[0].PackageName.ToString()!=Row.Mount)return false;
        Row.Class=Data.Data[0].AssetClassPath.GetAssetName().ToString();
        if(!Supported(Row.Class) || (Row.Class==TEXT("StaticMesh"))!=Row.Selected)return Refused(TEXT("return-class"));
        for(const auto& Dep:Data.DataDependencies)
        {
            const FString Key=Dep.ToString();
            if(Key==Row.Mount)continue;
            if(ValidModule(Key)){Row.Modules.AddUnique(Key);continue;}
            if(!SafeMount(Key))return Refused(TEXT("return-dependency"));
            Queue.AddUnique(Key);
            if(Queue.Num()>64)return Refused(TEXT("return-limit"));
            Row.Needs.AddUnique(Key.RightChop(6)+TEXT(".uasset"));
        }
        Plan.Rows.Add(MoveTemp(Row));
    }
    for(const auto& Row:Plan.Rows)if(!Inspect(Row,Plan.Rows))return false;
    return true;
}

static bool CurrentSelection(const FReturnPlan& Approved)
{
    FReturnPlan Now;
    if(!ReviewSelection(Approved.Requested,Approved.Operation,Now) || Now.Descriptor!=Approved.Descriptor ||
        Now.Total!=Approved.Total || Now.Rows.Num()!=Approved.Rows.Num())return false;
    for(int32 I=0;I<Now.Rows.Num();++I)
    {
        const auto& A=Approved.Rows[I];
        const auto& B=Now.Rows[I];
        if(A.Mount!=B.Mount || A.Sha!=B.Sha || A.Source!=B.Source || A.Selected!=B.Selected)return false;
    }
    return true;
}

static bool CollectSelection(const FReturnPlan& Approved)
{
    FWriteLease Lock;
    if(!Lock || !CurrentSelection(Approved))return false;
    // Publish by moving a complete, exclusive directory. A failed attempt remains distinguishable.
    const FString Final=Journal()/Approved.Operation;
    const FString Stage=Journal()/(TEXT("Returning-")+Approved.Operation);
    const FString Target=Stage/TEXT("Returned");
    const FString Output=Target/TEXT("Content");
    for(const auto& Folder:{Stage,Target,Output})
        if(!CreateDirectoryW(*WinPath(Folder),nullptr) || !PlainFile(Folder))return false;
    TArray<TSharedPtr<FJsonValue>> Records;
    for(const auto& Row:Approved.Rows)
    {
        const FString Dest=Output/Row.Name;
        const FString Folder=FPaths::GetPath(Dest);
        if(!IFileManager::Get().MakeDirectory(*Folder,true) || !PlainFile(Folder) ||
            !StandaloneFile(Row.Source) || FileHash(Row.Source)!=Row.Sha ||
            !CopyFileW(*WinPath(Row.Source),*WinPath(Dest),true) ||
            !PlainFile(Dest) || FileHash(Dest)!=Row.Sha)return Refused(TEXT("return-copy"));
        auto Entry=MakeShared<FJsonObject>();
        Entry->SetStringField(TEXT("mount"),Row.Mount);
        Entry->SetStringField(TEXT("class"),Row.Class);
        Entry->SetStringField(TEXT("sha256"),Row.Sha);
        Entry->SetBoolField(TEXT("selected"),Row.Selected);
        Records.Add(MakeShared<FJsonValueObject>(Entry));
    }
    auto Proof=MakeShared<FJsonObject>();
    Proof->SetStringField(TEXT("event"),TEXT("returned"));
    Proof->SetStringField(TEXT("operation"),Approved.Operation);
    Proof->SetStringField(TEXT("descriptor"),Approved.Descriptor);
    Proof->SetArrayField(TEXT("packages"),Records);
    if(!SaveNew(Target/TEXT("result.json"),Proof) || !CurrentSelection(Approved))return false;
    for(const auto& Row:Approved.Rows)
        if(!PlainFile(Output/Row.Name) || FileHash(Output/Row.Name)!=Row.Sha)return false;
    return PlainFile(Stage) && MoveFileW(*WinPath(Stage),*WinPath(Final));
}

static void CollectMenuSelection(TArray<FString> Names)
{
    if(!IsInGameThread() || !GIsEditor || IsRunningCommandlet() || FApp::IsUnattended())return;
    FReturnPlan Plan;
    if(!ReviewSelection(Names,FGuid::NewGuid().ToString(EGuidFormats::Digits).ToLower(),Plan))
    {
        FMessageDialog::Open(EAppMsgType::Ok,FText::FromString(TEXT("请核实选择、已保存状态、依赖和版本。 / Check the selection, saved state, dependencies and version.")));
        return;
    }
    const FString Output=Journal()/Plan.Operation/TEXT("Returned/Content");
    FString Review=Project()+TEXT("\n")+Output+TEXT("\n")+LexToString(Plan.Total)+TEXT(" B\n");
    for(const auto& Row:Plan.Rows)
        Review+=(Row.Selected?TEXT("所选 / Selection   "):TEXT("依赖 / Dependency   "))+Row.Mount+TEXT("\n");
    Review+=TEXT("有权复制以上文件并交给拾景预查？ / Do you have permission to copy these files for review in SceneTrove?");
    if(FMessageDialog::Open(EAppMsgType::YesNo,FText::FromString(Review))!=EAppReturnType::Yes)return;
    FMessageDialog::Open(EAppMsgType::Ok,FText::FromString(CollectSelection(Plan)?
        TEXT("在拾景中选择此目录并确认收集。 / Review this folder in SceneTrove to complete intake.\n")+Output:
        TEXT("已停止。请核对选择和原操作。 / Stopped. Check selection and operation.")));
}

static TSharedRef<::FExtender> ReturnMenu(const TArray<FAssetData>& Assets)
{
    TSharedRef<::FExtender> Menu=MakeShared<::FExtender>();
    TArray<FString> Names;
    if(ChosenMeshes(Assets,Names))
    {
        Menu->AddMenuExtension(TEXT("CommonAssetActions"),EExtensionHook::After,nullptr,
            FMenuExtensionDelegate::CreateLambda([Names](FMenuBuilder& Builder)
            {
                Builder.AddMenuEntry(FText::FromString(TEXT("添加到拾景 / Add to SceneTrove")),
                    FText::FromString(TEXT("预查所选网格和依赖 / Review selected meshes and dependencies")),
                    FSlateIcon(),FUIAction(FExecuteAction::CreateStatic(&CollectMenuSelection,Names)));
            }));
    }
    return Menu;
}
}
