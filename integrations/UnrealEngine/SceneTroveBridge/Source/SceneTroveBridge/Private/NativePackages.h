#pragma once

namespace SceneTroveExchange
{
namespace Native
{
struct FMember
{
    FString Name,Mount,Class,Source,Sha,Usage,Owner;
    TArray<FString> Modules,Needs;
    int64 Length=0;
    bool Selected=false;
    bool Reused=false;
};

struct FBatch
{
    FString File,Seal,Operation;
    TArray<FMember> Rows;
    bool Whole=false;
};

static bool SafeMount(const FString& Mount)
{
    if(!Mount.StartsWith(TEXT("/Game/"),ESearchCase::CaseSensitive) || Mount.Len()>=200 ||
       !FPackageName::IsValidLongPackageName(Mount) || Mount.Contains(TEXT("//")))return false;
    TArray<FString> Names;
    Mount.RightChop(6).ParseIntoArray(Names,TEXT("/"),false);
    for(const auto& Name:Names)if(!Simple(Name))return false;
    return !Names.IsEmpty();
}

static bool Supported(const FString& Name)
{
    return Name==TEXT("StaticMesh") || Name==TEXT("Material") || Name==TEXT("Texture2D");
}

static bool GetTextList(const FEntry& Record,const TCHAR* Key,TArray<FString>& Items)
{
    const TArray<TSharedPtr<FJsonValue>>* List=nullptr;
    if(!Record || !Record->TryGetArrayField(Key,List) || !List || List->Num()>128)return false;
    for(const auto& Item:*List)
    {
        FString Value;
        if(!Item || !Item->TryGetString(Value) || Value.IsEmpty() || Items.Contains(Value))return false;
        Items.Add(Value);
    }
    return true;
}

static bool ValidModule(const FString& Name)
{
    if(!Name.StartsWith(TEXT("/Script/"),ESearchCase::CaseSensitive) || Name.Len()>120 ||
        !Simple(Name.RightChop(8)))return false;
    // Do not load, install or enable any project module in response to a transfer.
    const UPackage* Package=FindPackage(nullptr,*Name);
    if(!Package || !Package->HasAnyPackageFlags(PKG_CompiledIn))return false;
    const FString Module=Name.RightChop(8);
    if(FModuleManager::Get().IsModuleLoaded(FName(*Module)))return true;
    // Engine DLLs can be linked as native dependencies without a module-manager load.
    // Require both the registered script package and the exact resident editor DLL.
    const FString File=FPaths::EngineDir()/TEXT("Binaries/Win64")/(TEXT("UnrealEditor-")+Module+TEXT(".dll"));
    return GetModuleHandleW(*WinPath(File))!=nullptr;
}

static bool Inspect(const FMember& Row,const TArray<FMember>& Batch)
{
    TArray<uint8> Bytes;
    if(!ReadLocal(Row.Source,Bytes) || Bytes.Num()!=Row.Length || ContentHash(Bytes)!=Row.Sha)return Refused(TEXT("package-bytes"));
    FMemoryReader File(Bytes,true);
    FPackageFileSummary Summary;
    File<<Summary;
    const auto& Engine=Summary.SavedByEngineVersion;
    if(File.IsError() || Summary.PackageName!=Row.Mount || Engine.GetMajor()!=5 ||
        Engine.GetMinor()!=9 || Engine.GetPatch()!=0 || Engine.GetChangelist()!=61469031 ||
        (Summary.GetPackageFlags()&(PKG_ContainsMap|PKG_Cooked|PKG_ContainsScript)))return Refused(TEXT("package-summary"));
    auto* Registry=IAssetRegistry::Get();
    if(!Registry)return false;
    FMemoryReader Input(Bytes,true);
    IAssetRegistry::FLoadPackageRegistryData Data(true);
    Registry->LoadPackageRegistryData(Input,Data);
    if(Input.IsError() || Data.Data.Num()!=1 || Data.Data[0].PackageName.ToString()!=Row.Mount ||
        Data.Data[0].AssetName.ToString()!=FPackageName::GetLongPackageAssetName(Row.Mount) ||
        Data.Data[0].AssetClassPath.ToString()!=TEXT("/Script/Engine.")+Row.Class)
        return Refused(TEXT("package-class"));
    for(const auto& Name:Row.Modules)
        if(!ValidModule(Name))
        {
            UE_LOG(LogTemp,Display,TEXT("SceneTrove requires an already registered module: %s"),*Name);
            return Refused(TEXT("required-module"));
        }
    TSet<FString> Required;
    for(const auto& Dep:Data.DataDependencies)
    {
        const FString Name=Dep.ToString();
        if(Name==Row.Mount)continue;
        if(Name.StartsWith(TEXT("/Script/")))
        {
            if(!Row.Modules.Contains(Name) || !ValidModule(Name))return Refused(TEXT("module-reference"));
        }
        else
        {
            const auto* Other=Batch.FindByPredicate([&](const auto& Item){return Item.Mount==Name;});
            if(!Other || !Row.Needs.Contains(Other->Name))return Refused(TEXT("missing-package-dependency"));
            Required.Add(Other->Name);
        }
    }
    return Required.Num()==Row.Needs.Num() || Refused(TEXT("dependency-mismatch"));
}

static FString Ownership(const FString& Mount)
{
    const FString Lower=Mount.ToLower();
    FTCHARToUTF8 Text(*Lower);
    TArray<uint8> Bytes;
    Bytes.Append(reinterpret_cast<const uint8*>(Text.Get()),Text.Length());
    const FString Key=ContentHash(Bytes);
    return Digest(Key)?Journal()/(TEXT("Native-")+Key+TEXT(".json")):FString();
}

static FString ObjectPath(const FString& Mount)
{
    return Mount+TEXT(".")+FPackageName::GetLongPackageAssetName(Mount);
}

static bool VerifyObjects(const TArray<FMember>& Rows,bool bSelect)
{
    TArray<FString> Files;
    for(const auto& Row:Rows)
    {
        const FString File=PackageFile(Row.Mount);
        if(!PlainFile(File) || FileHash(File)!=Row.Sha)return false;
        Files.Add(File);
    }
    auto* Registry=IAssetRegistry::Get();
    if(!Registry)return false;
    Registry->ScanFilesSynchronous(Files,true);
    Registry->WaitForCompletion();
    TArray<UObject*> Selection;
    for(const auto& Row:Rows)
    {
        UObject* Loaded=LoadObject<UObject>(nullptr,*ObjectPath(Row.Mount));
        if(!Loaded || Loaded->GetClass()->GetName()!=Row.Class || Loaded->GetOutermost()->IsDirty() ||
            Loaded->GetPathName()!=ObjectPath(Row.Mount))return Refused(TEXT("reload-package"));
        if(auto* Texture=Cast<UTexture2D>(Loaded); Texture && !Texture->Source.IsValid())return false;
        if(auto* Mesh=Cast<UStaticMesh>(Loaded))
        {
            if(!Mesh->GetNumSourceModels())return false;
            for(const auto& Slot:Mesh->GetStaticMaterials())
                if(!Slot.MaterialInterface || !Slot.MaterialInterface->IsA<UMaterial>())return false;
            if(Row.Selected)Selection.Add(Mesh);
        }
        TArray<FName> Deps;
        if(!Registry->GetDependencies(FName(*Row.Mount),Deps))return Refused(TEXT("package-registry"));
        for(const auto& Name:Deps)
        {
            const FString Path=Name.ToString();
            if(Path.StartsWith(TEXT("/Script/")) && ValidModule(Path))continue;
            if(!Rows.ContainsByPredicate([&](const auto& Item){return Item.Mount==Path;}))
                return Refused(TEXT("unexpected-dependency"));
        }
    }
    if(bSelect)
    {
        if(Selection.IsEmpty())return false;
        Browser().SyncBrowserToAssets(Selection);
    }
    return true;
}

static bool SameOwner(const FMember& Row,const FString& Owner)
{
    auto Prior=ReadJson(Ownership(Row.Mount));
    if(!Identifier(Owner) || !Match(Prior,TEXT("owner"),Owner) || !Match(Prior,TEXT("mount"),Row.Mount) ||
        !Match(Prior,TEXT("project"),TargetKey()) || !Match(Prior,TEXT("sha256"),Row.Sha) ||
        (!Row.Usage.IsEmpty() && !Match(Prior,TEXT("usage"),Row.Usage)))return false;
    auto Saved=ReadJson(Journal()/Owner/TEXT("saved.json"));
    return Match(Saved,TEXT("operation"),Owner) && Match(Saved,TEXT("target"),Project()) &&
        Match(Saved,TEXT("descriptor"),FileHash(Project())) && Match(Saved,TEXT("event"),TEXT("saved"));
}
}
}

namespace SceneTroveExchange::Native
{
static bool Header(const FString& Path,const FEntry& Doc,FBatch& Batch,FEntry& Plan)
{
    int32 Format=0;
    FString Line;
    Batch.File=Path;
    Batch.Seal=FileHash(Path);
    const FString Seal=FPaths::GetPath(Path)/TEXT("SHA256SUMS.txt");
    return Doc && FPaths::GetCleanFilename(Path)==TEXT("SceneTroveArchive.json") && PlainFile(Path) &&
        Digest(Batch.Seal) && PlainFile(Seal) && IFileManager::Get().FileSize(*Seal)<=256 &&
        FFileHelper::LoadFileToString(Line,*Seal) && Line==Batch.Seal+TEXT("  SceneTroveArchive.json\n") &&
        Doc->TryGetNumberField(TEXT("Format"),Format) && Format==2 &&
        Doc->TryGetStringField(TEXT("Id"),Batch.Operation) && Identifier(Batch.Operation) &&
        Receiver.Accepts(Doc,Path,Batch.Operation) && Row(Doc,TEXT("Native"),Plan) &&
        Plan->TryGetBoolField(TEXT("WholeGroup"),Batch.Whole);
}

static bool Review(const FString& Path,FBatch& Batch)
{
    const auto Doc=ReadJson(Path);
    FEntry Plan;
    if(!Header(Path,Doc,Batch,Plan))return Refused(TEXT("native-envelope"));
    const TArray<TSharedPtr<FJsonValue>>* Files=nullptr;
    const TArray<TSharedPtr<FJsonValue>>* Entries=nullptr;
    FString Library;
    if(!Doc->TryGetStringField(TEXT("LibraryId"),Library) || !Identifier(Library) ||
        !Doc->TryGetArrayField(TEXT("Files"),Files) || !Files || Files->IsEmpty() || Files->Num()>64 ||
        !Plan->TryGetArrayField(TEXT("Entries"),Entries) || !Entries || Entries->Num()!=Files->Num())return false;
    TSet<FString> Unique;
    int64 Total=0;
    for(const auto& Node:*Entries)
    {
        const FEntry* Entry=nullptr;
        FMember Info;
        if(!Node || !Node->TryGetObject(Entry) || !Entry || !Entry->IsValid() ||
            !(*Entry)->TryGetStringField(TEXT("Name"),Info.Name) ||
            !(*Entry)->TryGetStringField(TEXT("Mount"),Info.Mount) || !SafeMount(Info.Mount) ||
            !(*Entry)->TryGetStringField(TEXT("Class"),Info.Class) || !Supported(Info.Class) ||
            !GetTextList(*Entry,TEXT("Modules"),Info.Modules) || Info.Modules.IsEmpty())return false;
        TArray<FString> Parts;
        Info.Name.ParseIntoArray(Parts,TEXT("/"),false);
        if(Parts.Num()<2 || Parts.Num()>55 || !Identifier(Parts[0]) ||
            FPaths::GetExtension(Info.Name).ToLower()!=TEXT("uasset") ||
            FPaths::GetBaseFilename(Info.Name)!=FPackageName::GetLongPackageAssetName(Info.Mount) ||
            Info.Name.Contains(TEXT("\\")) || Info.Name.Contains(TEXT(":")) ||
            Unique.Contains(Info.Mount.ToLower()) || Unique.Contains(Info.Name.ToLower()))return false;
        for(const FString& Part:Parts)
        {
            if(Part.IsEmpty() || Part.Len()>200 || Part==TEXT(".") || Part==TEXT("..") ||
                Part.EndsWith(TEXT(".")) || Part.EndsWith(TEXT(" ")))return false;
        }
        Unique.Add(Info.Mount.ToLower());
        Unique.Add(Info.Name.ToLower());
        Info.Source=FPaths::GetPath(Path)/TEXT("Files")/Info.Name;
        if(!PlainFile(Info.Source))return Refused(TEXT("native-source"));
        Batch.Rows.Add(MoveTemp(Info));
    }
    TArray<FString> Queue;
    for(const auto& Node:*Files)
    {
        const FEntry* Entry=nullptr;
        FString Name,Sha,Rights;
        int64 Bytes=0;
        FEntry Asset;
        if(!Node || !Node->TryGetObject(Entry) || !Entry || !Entry->IsValid() ||
            !(*Entry)->TryGetStringField(TEXT("Name"),Name) ||
            !(*Entry)->TryGetStringField(TEXT("Sha256"),Sha) || !Digest(Sha) ||
            !(*Entry)->TryGetStringField(TEXT("Rights"),Rights) || !Digest(Rights) ||
            !(*Entry)->TryGetNumberField(TEXT("Bytes"),Bytes) || Bytes<=0 || Bytes>64*1024*1024 ||
            !Row(*Entry,TEXT("Asset"),Asset) || !Reference(Asset,Library))return false;
        Total+=Bytes;
        auto* Item=Batch.Rows.FindByPredicate([&](const auto& Value){return Value.Name==Name;});
        if(!Item || !Item->Sha.IsEmpty() || Total>(128LL<<20) || !GetTextList(*Entry,TEXT("Needs"),Item->Needs) ||
            !(*Entry)->TryGetBoolField(TEXT("Selected"),Item->Selected) ||
            (Item->Selected && Item->Class!=TEXT("StaticMesh")))return false;
        Item->Length=Bytes;
        Item->Sha=Sha.ToLower();
        const FString Id=Asset->GetStringField(TEXT("AssetId"));
        if(Unique.Contains(Id))return false;
        Unique.Add(Id);
        Item->Usage=Library+TEXT("/")+Id+TEXT("/")+Asset->GetStringField(TEXT("Revision"))+TEXT("/")+Rights;
        if(Item->Selected)Queue.Add(Name);
        Item->Owner=Batch.Operation;
        const FString Mark=Ownership(Item->Mount);
        if(Mark.IsEmpty())return false;
        if(!Fresh(Item->Mount))
        {
            auto Existing=ReadJson(Mark);
            const FString Current=PackageFile(Item->Mount);
            if(!Existing || !Existing->TryGetStringField(TEXT("owner"),Item->Owner) ||
                !SameOwner(*Item,Item->Owner) || !PlainFile(Current) || FileHash(Current)!=Item->Sha ||
                (FindPackage(nullptr,*Item->Mount) && FindPackage(nullptr,*Item->Mount)->IsDirty()))
                return Refused(TEXT("native-conflict"));
            Item->Reused=true;
        }
        else if(FPaths::FileExists(Mark))return Refused(TEXT("missing-previous-package"));
    }
    TSet<FString> Seen;
    for(int32 Index=0;Index<Queue.Num();++Index)
    {
        const FString Name=Queue[Index];
        const auto* Item=Batch.Rows.FindByPredicate([&](const auto& Val){return Val.Name==Name;});
        if(!Item || Seen.Contains(Name))continue;
        Seen.Add(Name);
        for(const auto& Required:Item->Needs)
        {
            if(!Required.StartsWith(Name.Left(33),ESearchCase::CaseSensitive))return false;
            Queue.Add(Required);
        }
    }
    if(Seen.Num()!=Batch.Rows.Num())return Refused(TEXT("native-closure"));
    for(const auto& Item:Batch.Rows)if(!Inspect(Item,Batch.Rows))return false;
    return true;
}

static TSharedRef<FJsonObject> Proof(const FBatch& Batch)
{
    auto Info=MakeShared<FJsonObject>();
    Info->SetNumberField(TEXT("version"),1);
    Info->SetStringField(TEXT("event"),TEXT("saved"));
    Info->SetStringField(TEXT("operation"),Batch.Operation);
    Info->SetStringField(TEXT("target"),Project());
    Info->SetStringField(TEXT("descriptor"),FileHash(Project()));
    Info->SetStringField(TEXT("manifest"),Batch.Seal);
    Info->SetStringField(TEXT("createdBy"),Instance());
    Info->SetStringField(TEXT("host"),TEXT("ue"));
    Info->SetStringField(TEXT("host_version"),FEngineVersion::Current().ToString(EVersionComponent::Patch));
    TArray<TSharedPtr<FJsonValue>> Rows;
    for(const auto& Item:Batch.Rows)
    {
        auto Entry=MakeShared<FJsonObject>();
        Entry->SetStringField(TEXT("mount"),Item.Mount);
        Entry->SetStringField(TEXT("class"),Item.Class);
        Entry->SetStringField(TEXT("sha256"),Item.Sha);
        Entry->SetStringField(TEXT("action"),Item.Reused?TEXT("reuse"):TEXT("create"));
        Entry->SetStringField(TEXT("owner"),Item.Owner);
        Rows.Add(MakeShared<FJsonValueObject>(Entry));
    }
    Info->SetArrayField(TEXT("packages"),Rows);
    return Info;
}

static bool Saved(const FString& Id,const FString& Seal,bool Reopen)
{
    if(!Identifier(Id))return false;
    auto Stored=ReadJson(Journal()/Id/TEXT("saved.json"));
    FString Session,Hash;
    const TArray<TSharedPtr<FJsonValue>>* Objects=nullptr;
    if(!Stored || !Match(Stored,TEXT("event"),TEXT("saved")) || !Match(Stored,TEXT("operation"),Id) ||
        !Match(Stored,TEXT("target"),Project()) || !Match(Stored,TEXT("descriptor"),FileHash(Project())) ||
        !Stored->TryGetStringField(TEXT("manifest"),Hash) || !Digest(Hash) || (!Seal.IsEmpty() && Hash!=Seal) ||
        !Stored->TryGetStringField(TEXT("createdBy"),Session) || !Identifier(Session) ||
        (Reopen && Session==Instance()) || !Stored->TryGetArrayField(TEXT("packages"),Objects) ||
        !Objects || Objects->IsEmpty() || Objects->Num()>64)return false;
    TArray<FMember> Rows;
    for(const auto& Node:*Objects)
    {
        const FEntry* Entry=nullptr;
        FMember Item;
        if(!Node || !Node->TryGetObject(Entry) || !Entry || !Entry->IsValid() ||
            !(*Entry)->TryGetStringField(TEXT("mount"),Item.Mount) || !SafeMount(Item.Mount) ||
            !(*Entry)->TryGetStringField(TEXT("class"),Item.Class) || !Supported(Item.Class) ||
            !(*Entry)->TryGetStringField(TEXT("sha256"),Item.Sha) || !Digest(Item.Sha) ||
            !(*Entry)->TryGetStringField(TEXT("owner"),Item.Owner) || !SameOwner(Item,Item.Owner) ||
            !Match(*Entry,TEXT("action"),Id==Item.Owner?TEXT("create"):TEXT("reuse")))return false;
        Item.Selected=Item.Class==TEXT("StaticMesh");
        Rows.Add(MoveTemp(Item));
    }
    if(!VerifyObjects(Rows,true))return false;
    if(!Reopen)return true;
    const FString Report=Journal()/Id/TEXT("reopened.json");
    if(FPaths::FileExists(Report))
    {
        const auto Seen=ReadJson(Report);
        return Match(Seen,TEXT("event"),TEXT("reopened")) && Match(Seen,TEXT("operation"),Id) &&
            Match(Seen,TEXT("target"),Project()) && Match(Seen,TEXT("manifest"),Hash) &&
            Match(Seen,TEXT("descriptor"),FileHash(Project()));
    }
    Stored->SetStringField(TEXT("event"),TEXT("reopened"));
    Stored->SetStringField(TEXT("observedBy"),Instance());
    Stored->SetNumberField(TEXT("verified_utc"),static_cast<double>(FDateTime::UtcNow().ToUnixTimestamp()));
    return SaveNew(Report,Stored.ToSharedRef());
}

static bool Same(const FBatch& Left,const FBatch& Right)
{
    if(Left.Seal!=Right.Seal || Left.Operation!=Right.Operation || Left.Rows.Num()!=Right.Rows.Num())return false;
    for(int32 I=0;I<Left.Rows.Num();I++)
    {
        const auto& A=Left.Rows[I];
        const auto& B=Right.Rows[I];
        if(A.Owner!=B.Owner || A.Reused!=B.Reused || A.Mount!=B.Mount || A.Sha!=B.Sha)return false;
    }
    return true;
}

static bool EnsureParent(const FString& Mount)
{
    if(!SafeMount(Mount))return false;
    FString Folder=FPaths::ConvertRelativePathToFull(FPaths::ProjectContentDir());
    TArray<FString> Names;
    Mount.RightChop(6).ParseIntoArray(Names,TEXT("/"),false);
    for(int32 I=0;I<Names.Num()-1;++I)
    {
        Folder=Folder/Names[I];
        if(!FPaths::DirectoryExists(Folder) && !CreateDirectoryW(*WinPath(Folder),nullptr))return false;
        if(!PlainFile(Folder))return false;
    }
    return FPaths::IsSamePath(Folder,FPaths::GetPath(PackageFile(Mount)));
}

static bool Apply(const FBatch& Approved)
{
    FWriteLease Guard;
    FBatch Active;
    if(!Guard || !Review(Approved.File,Active))return false;
    const FString Folder=Journal()/Active.Operation;
    if(FPaths::DirectoryExists(Folder))
        return Active.Seal==Approved.Seal && Active.Operation==Approved.Operation && Saved(Active.Operation,Active.Seal,false);
    if(!Same(Active,Approved) || !CreateDirectoryW(*WinPath(Folder),nullptr) || !PlainFile(Folder))return false;
    const auto Record=Proof(Active);
    Record->SetStringField(TEXT("event"),TEXT("intent"));
    if(!SaveNew(Folder/TEXT("intent.json"),Record))return Refused(TEXT("native-intent"));
    TMap<FString,FString> Pending;
    for(const auto& Item:Active.Rows)
    {
        if(Item.Reused)continue;
        const FString Temp=Folder/(FGuid::NewGuid().ToString(EGuidFormats::Digits)+TEXT(".pending"));
        if(!PlainFile(Item.Source) || !CopyFileW(*WinPath(Item.Source),*WinPath(Temp),true) ||
            !PlainFile(Temp) || FileHash(Temp)!=Item.Sha || !Fresh(Item.Mount))return Refused(TEXT("native-stage"));
        Pending.Add(Item.Mount,Temp);
    }
    FBatch Current;
    if(!Review(Approved.File,Current) || !Same(Active,Current) ||
        !Match(Record,TEXT("descriptor"),FileHash(Project())))return Refused(TEXT("native-recheck"));
    // Each move is a no-replace publish. Incomplete results retain the intent. Never replay a partial batch.
    for(const auto& Item:Active.Rows)
    {
        if(Item.Reused)continue;
        const FString& Temp=Pending.FindChecked(Item.Mount);
        if(!EnsureParent(Item.Mount) || !Fresh(Item.Mount) || !PlainFile(Temp) ||
            FileHash(Temp)!=Item.Sha || !MoveFileW(*WinPath(Temp),*WinPath(PackageFile(Item.Mount))))
            return Refused(TEXT("native-publish"));
    }
    if(!VerifyObjects(Active.Rows,true))return Refused(TEXT("native-readback"));
    for(const auto& Item:Active.Rows)
    {
        if(Item.Reused)continue;
        auto Index=MakeShared<FJsonObject>();
        Index->SetStringField(TEXT("owner"),Active.Operation);
        Index->SetStringField(TEXT("mount"),Item.Mount);
        Index->SetStringField(TEXT("project"),TargetKey());
        Index->SetStringField(TEXT("sha256"),Item.Sha);
        Index->SetStringField(TEXT("usage"),Item.Usage);
        if(!SaveNew(Ownership(Item.Mount),Index))return Refused(TEXT("native-owner"));
    }
    Record->SetStringField(TEXT("event"),TEXT("saved"));
    return SaveNew(Folder/TEXT("saved.json"),Record) && Saved(Active.Operation,Active.Seal,false);
}

static bool Confirm(const FString& Path)
{
    FBatch Batch;
    if(!Review(Path,Batch))return false;
    FString Detail=Project()+TEXT("\n")+Batch.Operation+TEXT("\n")+
        (Batch.Whole?TEXT("整个分组 / Whole source group\n"):TEXT("按需 / Selected packages and dependencies\n"));
    for(const auto& Item:Batch.Rows)
    {
        Detail+=Item.Reused?TEXT("定位 / Locate   "):TEXT("新增 / Add   ");
        Detail+=Item.Mount+TEXT("  ")+Item.Class+TEXT("\n");
    }
    Detail+=TEXT("只迁移可信来源，不覆盖。继续？ / Migrate trusted packages without replacing files?");
    if(FMessageDialog::Open(EAppMsgType::YesNo,FText::FromString(Detail))!=EAppReturnType::Yes)return true;
    return Apply(Batch);
}

static bool IsNative(const FString& File)
{
    const auto Value=ReadJson(File);
    return Value && Value->HasField(TEXT("Native"));
}
}
