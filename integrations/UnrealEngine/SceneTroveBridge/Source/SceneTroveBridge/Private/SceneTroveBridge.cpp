#include "CoreMinimal.h"
#include "Containers/Ticker.h"
#include "DesktopPlatformModule.h"
#include "IDesktopPlatform.h"
#include "HAL/IConsoleManager.h"
#include "Misc/MessageDialog.h"
#include "Misc/EngineVersion.h"
#include "Windows/WindowsHWrapper.h"
#include "Windows/AllowWindowsPlatformTypes.h"
#include <bcrypt.h>
#include "Windows/HideWindowsPlatformTypes.h"
#pragma comment(lib,"bcrypt.lib")
#include "AssetImportTask.h"
#include "AssetRegistry/AssetRegistryModule.h"
#include "AssetToolsModule.h"
#include "ContentBrowserModule.h"
#include "ContentBrowserDelegates.h"
#include "Framework/MultiBox/MultiBoxBuilder.h"
#include "Input/DragAndDrop.h"
#include "Engine/StaticMesh.h"
#include "Engine/Texture2D.h"
#include "Factories/FbxFactory.h"
#include "Factories/FbxImportUI.h"
#include "IContentBrowserSingleton.h"
#include "Materials/Material.h"
#include "Materials/MaterialExpressionTextureSample.h"
#include "Misc/FileHelper.h"
#include "Misc/PackageName.h"
#include "Modules/ModuleManager.h"
#include "Serialization/JsonReader.h"
#include "Serialization/JsonSerializer.h"
#include "UObject/SavePackage.h"
#include "UObject/PackageFileSummary.h"
#include "Serialization/MemoryReader.h"

namespace SceneTroveExchange
{
static FString ContentHash(TArray<uint8>& Bytes)
{
    // UE 5.9's generic platform hook has no Windows implementation. Use the
    // operating system's SHA-256 provider so an unsupported digest fails closed.
    BCRYPT_ALG_HANDLE Provider=nullptr;
    BCRYPT_HASH_HANDLE Hash=nullptr;
    uint8 Output[32]{};
    if(BCryptOpenAlgorithmProvider(&Provider,BCRYPT_SHA256_ALGORITHM,nullptr,0)<0)return {};
    bool Done=BCryptCreateHash(Provider,&Hash,nullptr,0,nullptr,0,0)>=0 &&
        BCryptHashData(Hash,Bytes.GetData(),static_cast<ULONG>(Bytes.Num()),0)>=0 &&
        BCryptFinishHash(Hash,Output,sizeof(Output),0)>=0;
    if(Hash)BCryptDestroyHash(Hash);
    BCryptCloseAlgorithmProvider(Provider,0);
    return Done?BytesToHex(Output,UE_ARRAY_COUNT(Output)).ToLower():FString();
}

static FString WinPath(const FString& Path)
{
    FString Full=FPaths::ConvertRelativePathToFull(Path).Replace(TEXT("/"),TEXT("\\"));
    return Full.Len()>=240?FString(TEXT("\\\\?\\"))+Full:Full;
}

static bool ReadLocal(const FString& Path,TArray<uint8>& Bytes)
{
    HANDLE File=CreateFileW(*WinPath(Path),GENERIC_READ,FILE_SHARE_READ,nullptr,OPEN_EXISTING,
        FILE_FLAG_OPEN_REPARSE_POINT|FILE_FLAG_SEQUENTIAL_SCAN,nullptr);
    if(File==INVALID_HANDLE_VALUE)return false;
    LARGE_INTEGER Length{};
    DWORD Count=0;
    bool Ok=GetFileSizeEx(File,&Length) && Length.QuadPart>0 && Length.QuadPart<=(64LL<<20);
    if(Ok)
    {
        Bytes.SetNumUninitialized(static_cast<int32>(Length.QuadPart));
        Ok=ReadFile(File,Bytes.GetData(),static_cast<DWORD>(Bytes.Num()),&Count,nullptr) && Count==static_cast<DWORD>(Bytes.Num());
    }
    CloseHandle(File);
    return Ok;
}

static FString FileHash(const FString& File)
{
    TArray<uint8> Bytes;
    return ReadLocal(File,Bytes)?ContentHash(Bytes):FString();
}

static bool Simple(const FString& Value)
{
    if(Value.IsEmpty() || Value.Len()>60)return false;
    for(TCHAR C:Value)if(!FChar::IsAlnum(C) && C!='_')return false;
    return true;
}

static FString PackageFile(const FString& Name)
{
    FString File;
    if(!Name.StartsWith(TEXT("/Game/")) || !FPackageName::IsValidLongPackageName(Name) ||
        !FPackageName::TryConvertLongPackageNameToFilename(Name,File,FPackageName::GetAssetPackageExtension()))return {};
    return FPaths::ConvertRelativePathToFull(File);
}

static bool PlainFile(const FString& Path);

static bool Identifier(const FString& Text)
{
    FGuid Id;
    return FGuid::ParseExact(Text,EGuidFormats::Digits,Id) && Id.IsValid() &&
        Id.ToString(EGuidFormats::Digits).ToLower()==Text;
}

static bool Digest(const FString& Text)
{
    if(Text.Len()!=64)return false;
    for(TCHAR C:Text)if(!FChar::IsHexDigit(C))return false;
    return true;
}

static bool Reference(const TSharedPtr<FJsonObject>& Value,const FString& ExpectedLibrary)
{
    FString Library,Asset,Revision;
    int64 Version=0;
    return Value && Value->TryGetStringField(TEXT("LibraryId"),Library) && Identifier(Library) &&
        (ExpectedLibrary.IsEmpty() || Library==ExpectedLibrary) && Value->TryGetStringField(TEXT("AssetId"),Asset) &&
        Identifier(Asset) && Value->TryGetStringField(TEXT("Revision"),Revision) &&
        Revision.IsNumeric() && LexTryParseString(Version,*Revision) && Version>0 &&
        Revision==LexToString(Version);
}

static bool Fresh(const FString& Name)
{
    const FString File=PackageFile(Name);
    return !File.IsEmpty() && !FindPackage(nullptr,*Name) && !FPaths::FileExists(File);
}

static bool Save(UObject* Asset)
{
    if(!Asset || !Asset->IsAsset())return false;
    UPackage* Package=Asset->GetOutermost();
    const FString File=PackageFile(Package->GetName());
    if(File.IsEmpty() || FPaths::FileExists(File))return false;
    FSavePackageArgs Args;
    Args.TopLevelFlags=RF_Public|RF_Standalone;
    Args.SaveFlags=SAVE_NoError;
    return UPackage::SavePackage(Package,Asset,*File,Args) && FileHash(File).Len()==64;
}

static UObject* Import(const FString& File,const FString& Folder,const FString& Name,bool bMesh)
{
    if(!Fresh(Folder/Name))return nullptr;
    UAssetImportTask* Task=NewObject<UAssetImportTask>();
    Task->Filename=File;
    Task->DestinationPath=Folder;
    Task->DestinationName=Name;
    Task->bAutomated=true;
    Task->bReplaceExisting=false;
    Task->bSave=false;
    Task->bAsync=false;
    if(bMesh)
    {
        UFbxImportUI* Ui=NewObject<UFbxImportUI>(Task);
        Ui->bImportMesh=true;
        Ui->bImportAsSkeletal=false;
        Ui->bImportMaterials=false;
        Ui->bImportTextures=false;
        Ui->bImportAnimations=false;
        Ui->bAutomatedImportShouldDetectType=false;
        Ui->MeshTypeToImport=FBXIT_StaticMesh;
        Ui->OriginalImportType=FBXIT_StaticMesh;
        UFbxFactory* Factory=NewObject<UFbxFactory>(Task);
        Factory->SetDetectImportTypeOnImport(false);
        Factory->ImportUI=Ui;
        Task->Factory=Factory;
        Task->Options=Ui;
    }
    FAssetToolsModule::GetModule().Get().ImportAssetTasks({Task});
    const auto& Items=Task->GetObjects();
    if(Items.Num()!=1 || !Items[0] || Items[0]->GetOutermost()->GetName()!=Folder/Name)return nullptr;
    return Items[0];
}

struct FPlan
{
    FString Archive,ArchiveDigest,MeshRights,TextureRights;
    TSharedPtr<FJsonObject> MeshReference,TextureReference;
    FString Operation,Folder,MeshName,TextureName,MaterialName,MeshFile,TextureFile,MeshHash,TextureHash;
    bool Valid() const
    {
        FGuid Id;
        if(!FGuid::ParseExact(Operation,EGuidFormats::Digits,Id) || !Folder.StartsWith(TEXT("/Game/")) ||
            !Simple(Folder.RightChop(6)) || !Simple(MeshName) || !Simple(MaterialName) || !Simple(TextureName) ||
            MeshName.Equals(MaterialName,ESearchCase::IgnoreCase) || MeshName.Equals(TextureName,ESearchCase::IgnoreCase) ||
            MaterialName.Equals(TextureName,ESearchCase::IgnoreCase))return false;
        if(!Archive.IsEmpty())
        {
            return PlainFile(Archive) && PlainFile(MeshFile) && PlainFile(TextureFile) &&
                ArchiveDigest.Len()==64 && FileHash(Archive)==ArchiveDigest &&
                MeshHash.Len()==64 && TextureHash.Len()==64 &&
                FileHash(MeshFile)==MeshHash && FileHash(TextureFile)==TextureHash;
        }
        const FString Source=FPaths::ConvertRelativePathToFull(FPaths::ProjectDir())/TEXT("BridgeInbox");
        return FPaths::IsSamePath(MeshFile,Source/(MeshName+TEXT(".fbx"))) &&
            FPaths::IsSamePath(TextureFile,Source/(TextureName+TEXT(".png"))) &&
            MeshHash.Len()==64 && TextureHash.Len()==64 &&
            FileHash(MeshFile)==MeshHash && FileHash(TextureFile)==TextureHash;
    }
    bool CanCreate() const
    {
        return Valid() && Fresh(Folder/MeshName) && Fresh(Folder/TextureName) && Fresh(Folder/MaterialName);
    }

    bool Create() const
    {
        if(!CanCreate())return false;
        UTexture2D* Texture=Cast<UTexture2D>(Import(TextureFile,Folder,TextureName,false));
        if(!Texture)return false;
        UStaticMesh* Mesh=Cast<UStaticMesh>(Import(MeshFile,Folder,MeshName,true));
        if(!Mesh || Mesh->GetStaticMaterials().Num()!=1 || !Valid() || !Fresh(Folder/MaterialName))return false;
        UPackage* Package=CreatePackage(*(Folder/MaterialName));
        UMaterial* Material=NewObject<UMaterial>(Package,*MaterialName,RF_Public|RF_Standalone);
        UMaterialExpressionTextureSample* Sample=NewObject<UMaterialExpressionTextureSample>(Material);
        Sample->Texture=Texture;
        Sample->SamplerType=SAMPLERTYPE_Color;
        Material->GetExpressionCollection().AddExpression(Sample);
        Material->GetEditorOnlyData()->BaseColor.Connect(0,Sample);
        FAssetRegistryModule::AssetCreated(Material);
        Material->PostEditChange();
        Mesh->SetMaterial(0,Material);
        Mesh->PostEditChange();
        return Save(Texture) && Save(Material) && Save(Mesh);
    }

    UStaticMesh* Resolve() const
    {
        auto Path=[&](const FString& Name){return (Folder/Name)+TEXT(".")+Name;};
        UStaticMesh* Mesh=LoadObject<UStaticMesh>(nullptr,*Path(MeshName));
        UTexture2D* Texture=LoadObject<UTexture2D>(nullptr,*Path(TextureName));
        UMaterial* Material=LoadObject<UMaterial>(nullptr,*Path(MaterialName));
        if(!Mesh || !Texture || !Material || !Material->GetEditorOnlyData())
        {
            UE_LOG(LogTemp,Warning,TEXT("SceneTrove: missing mesh, texture or material data"));
            return nullptr;
        }
        // NullRHI may have no platform mips. Validate the actual editor source, including
        // the complete top mip. Keep the platform-dimension check on a rendering host.
        auto& Source=Texture->Source;
        TArray64<uint8> Pixels;
        const int64 Expected=Source.IsValid() && Source.GetNumMips()>0?Source.CalcMipSize(0):0;
        const bool Readable=Expected>0 && Expected<=(256LL<<20) && Source.GetSizeX()>0 &&
            Source.GetSizeY()>0 && Source.GetMipData(Pixels,0) && Pixels.Num()==Expected;
        const bool Linked=Mesh->GetStaticMaterials().Num()==1 && Mesh->GetMaterial(0)==Material;
        const bool Clean=!Mesh->GetOutermost()->IsDirty() && !Material->GetOutermost()->IsDirty() &&
            !Texture->GetOutermost()->IsDirty();
        const bool Renderable=Texture->GetSizeX()>0 && Texture->GetSizeY()>0;
        auto* Input=Cast<UMaterialExpressionTextureSample>(Material->GetEditorOnlyData()->BaseColor.Expression);
        const bool BaseColor=Input && Input->Texture==Texture;
        UE_LOG(LogTemp,Display,TEXT("SceneTrove readback: source=%lldx%lld bytes=%lld expected=%lld platform=%dx%d render=%d linked=%d clean=%d base=%d"),
            static_cast<long long>(Source.GetSizeX()),static_cast<long long>(Source.GetSizeY()),
            static_cast<long long>(Pixels.Num()),static_cast<long long>(Expected),Texture->GetSizeX(),Texture->GetSizeY(),
            int32(FApp::CanEverRender()),int32(Linked),int32(Clean),int32(BaseColor));
        if(!Readable || !Linked || !Clean || !BaseColor || (FApp::CanEverRender() && !Renderable))return nullptr;
        return Mesh;
    }
};

static IContentBrowserSingleton& Browser()
{
    return FModuleManager::LoadModuleChecked<FContentBrowserModule>("ContentBrowser").Get();
}

static bool Refused(const TCHAR* Step)
{
    UE_LOG(LogTemp,Display,TEXT("SceneTrove validation stopped at %s"),Step);
    return false;
}

static bool PlainFile(const FString& Path)
{
    // Check the actual opened object. A restricted editor may read its approved files
    // without having permission to enumerate higher-level user directories.
    FString Full=FPaths::ConvertRelativePathToFull(Path);
    Full.ReplaceInline(TEXT("/"),TEXT("\\"));
    while(Full.Len()>3 && Full.EndsWith(TEXT("\\")))Full.LeftChopInline(1);
    if(Full.Len()<4 || Full.Len()>8190 || !FChar::IsAlpha(Full[0]) || Full.Mid(1,2)!=TEXT(":\\") ||
        Full.Mid(2).Contains(TEXT(":")) || Full.Contains(TEXT("..")) ||
        GetDriveTypeW(*Full.Left(3))!=DRIVE_FIXED)return Refused(TEXT("path-form"));
    HANDLE File=CreateFileW(*WinPath(Full),FILE_READ_ATTRIBUTES,FILE_SHARE_READ|FILE_SHARE_WRITE|FILE_SHARE_DELETE,
        nullptr,OPEN_EXISTING,FILE_FLAG_BACKUP_SEMANTICS|FILE_FLAG_OPEN_REPARSE_POINT,nullptr);
    if(File==INVALID_HANDLE_VALUE)return Refused(TEXT("object-access"));
    BY_HANDLE_FILE_INFORMATION Info{};
    TArray<WCHAR> Name;
    Name.SetNumUninitialized(Full.Len()+8);
    const DWORD Count=GetFinalPathNameByHandleW(File,Name.GetData(),Name.Num(),FILE_NAME_NORMALIZED|VOLUME_NAME_DOS);
    const bool Same=Count>0 && Count<static_cast<DWORD>(Name.Num()) &&
        (FString(TEXT("\\\\?\\"))+Full).Equals(Name.GetData(),ESearchCase::IgnoreCase);
    const bool Present=GetFileType(File)==FILE_TYPE_DISK && GetFileInformationByHandle(File,&Info) &&
        !(Info.dwFileAttributes&(FILE_ATTRIBUTE_OFFLINE|FILE_ATTRIBUTE_REPARSE_POINT|FILE_ATTRIBUTE_DEVICE|
            FILE_ATTRIBUTE_RECALL_ON_DATA_ACCESS|FILE_ATTRIBUTE_RECALL_ON_OPEN));
    bool OnlyData=true;
    if(Same && Present && !(Info.dwFileAttributes&FILE_ATTRIBUTE_DIRECTORY))
    {
        alignas(FILE_STREAM_INFO) uint8 Storage[1024]{};
        auto* Stream=reinterpret_cast<FILE_STREAM_INFO*>(Storage);
        OnlyData=Info.nNumberOfLinks==1 && GetFileInformationByHandleEx(File,FileStreamInfo,Storage,sizeof(Storage)) &&
            Stream->NextEntryOffset==0 && Stream->StreamNameLength==7*sizeof(WCHAR) &&
            FCString::Strncmp(Stream->StreamName,TEXT("::$DATA"),7)==0;
    }
    CloseHandle(File);
    if(!Same)return Refused(TEXT("resolved-name"));
    if(!Present)return Refused(TEXT("offline-or-redirected"));
    return OnlyData || Refused(TEXT("additional-stream-or-link"));
}

static TSharedPtr<FJsonObject> ReadJson(const FString& Path)
{
    if(!PlainFile(Path) || IFileManager::Get().FileSize(*Path)>65536)return nullptr;
    FString Data;
    if(!FFileHelper::LoadFileToString(Data,*Path))return nullptr;
    TSharedPtr<FJsonObject> Object;
    auto Reader=TJsonReaderFactory<>::Create(Data);
    return FJsonSerializer::Deserialize(Reader,Object)?Object:nullptr;
}

static bool SaveNew(const FString& Path,const TSharedRef<FJsonObject>& Record)
{
    FString Data;
    auto Writer=TJsonWriterFactory<>::Create(&Data);
    return FJsonSerializer::Serialize(Record,Writer) && FFileHelper::SaveStringToFile(Data,*Path,
        FFileHelper::EEncodingOptions::ForceUTF8WithoutBOM,&IFileManager::Get(),FILEWRITE_NoReplaceExisting);
}

}

#include "SessionLink.h"

namespace SceneTroveExchange
{
static bool ReadArchive(const FString& Path,FPlan& Task)
{
    if(!PlainFile(Path) || FPaths::GetCleanFilename(Path)!=TEXT("SceneTroveArchive.json"))return Refused(TEXT("manifest-location"));
    const FString Parent=FPaths::GetPath(Path);
    const FString Seal=Parent/TEXT("SHA256SUMS.txt");
    const FString Expected=FileHash(Path);
    FString Line;
    if(!PlainFile(Seal) || Expected.Len()!=64 || IFileManager::Get().FileSize(*Seal)>256 ||
        !FFileHelper::LoadFileToString(Line,*Seal) || Line!=Expected+TEXT("  SceneTroveArchive.json\n"))return Refused(TEXT("manifest-checksum"));
    const auto Record=ReadJson(Path);
    const TArray<TSharedPtr<FJsonValue>>* Files=nullptr;
    FGuid Id;
    FString Library;
    int32 Format=0;
    if(!Record || !Record->TryGetNumberField(TEXT("Format"),Format) || (Format!=1 && Format!=2) ||
        !Record->TryGetStringField(TEXT("Id"),Task.Operation) || !FGuid::ParseExact(Task.Operation,EGuidFormats::Digits,Id) ||
        !Record->TryGetStringField(TEXT("LibraryId"),Library) || !FGuid::ParseExact(Library,EGuidFormats::Digits,Id) ||
        !Record->TryGetArrayField(TEXT("Files"),Files) || Files->Num()!=2)return Refused(TEXT("manifest-fields"));
    if(Format==2?!Receiver.Accepts(Record,Path,Task.Operation):
        (Record->HasField(TEXT("Binding")) || FPaths::GetCleanFilename(FPaths::GetPath(Parent)).StartsWith(TEXT("SceneTroveSession-"))))
        return Refused(TEXT("host-session"));
    for(const auto& Value:*Files)
    {
        const TSharedPtr<FJsonObject>* Row=nullptr;
        const TArray<TSharedPtr<FJsonValue>>* Needs=nullptr;
        const TSharedPtr<FJsonObject>* Asset=nullptr;
        int64 Bytes=0;
        FString Name,Hash,Rights,Group,Leaf;
        bool Selected=false;
        if(!Value || !Value->TryGetObject(Row) || !Row || !Row->IsValid() ||
            !(*Row)->TryGetBoolField(TEXT("Selected"),Selected) || !Selected ||
            !(*Row)->TryGetObjectField(TEXT("Asset"),Asset) || !Asset || !Reference(*Asset,Library) ||
            !(*Row)->TryGetNumberField(TEXT("Bytes"),Bytes) || Bytes<=0 || Bytes>64*1024*1024 ||
            !(*Row)->TryGetArrayField(TEXT("Needs"),Needs) || !Needs->IsEmpty() ||
            !(*Row)->TryGetStringField(TEXT("Rights"),Rights) || !Digest(Rights) ||
            !(*Row)->TryGetStringField(TEXT("Sha256"),Hash) || Hash.Len()!=64 ||
            !(*Row)->TryGetStringField(TEXT("Name"),Name) || !Name.Split(TEXT("/"),&Group,&Leaf) ||
            !FGuid::ParseExact(Group,EGuidFormats::Digits,Id) || FPaths::GetCleanFilename(Leaf)!=Leaf ||
            Leaf.Contains(TEXT("\\")) || !Simple(FPaths::GetBaseFilename(Leaf)))return Refused(TEXT("source-record"));
        FString File=Parent/TEXT("Files")/Name;
        if(!PlainFile(File) || IFileManager::Get().FileSize(*File)!=Bytes || FileHash(File)!=Hash.ToLower())return Refused(TEXT("member-checksum"));
        const FString Type=FPaths::GetExtension(Leaf).ToLower();
        if(Type==TEXT("fbx") && Task.MeshFile.IsEmpty())
        {
            Task.MeshReference=*Asset;
            Task.MeshRights=Rights;
            Task.MeshFile=File;
            Task.MeshName=FPaths::GetBaseFilename(File);
            Task.MeshHash=Hash.ToLower();
        }
        else if(Type==TEXT("png") && Task.TextureFile.IsEmpty())
        {
            Task.TextureReference=*Asset;
            Task.TextureRights=Rights;
            Task.TextureFile=File;
            Task.TextureName=FPaths::GetBaseFilename(File);
            Task.TextureHash=Hash.ToLower();
        }
        else return Refused(TEXT("member-format"));
    }
    if(!Identifier(Task.Operation) || !Task.MeshReference || !Task.TextureReference ||
        Task.MeshReference->GetStringField(TEXT("AssetId"))==Task.TextureReference->GetStringField(TEXT("AssetId")))return Refused(TEXT("source-identities"));
    Task.MaterialName=TEXT("M_")+Task.MeshName;
    Task.Folder=TEXT("/Game/ST_")+(Task.MeshHash.Left(12)+Task.TextureHash.Left(12));
    Task.Archive=Path;
    Task.ArchiveDigest=Expected;
    return Task.Valid() || Refused(TEXT("plan-validation"));
}

}

#include "ProjectHistory.h"
#include "NativePackages.h"
#include "NativeReturn.h"

namespace SceneTroveExchange
{
namespace Navigation
{
static FTSTicker::FDelegateHandle TickHandle;
static int64 SentUntil=0;
static constexpr int32 Reverse=FNavigationChannel::Slot;

static bool Bound()
{
    return !Receiver.Key.IsEmpty() && Receiver.Navigation.View && IsInGameThread() &&
        GIsEditor && !IsRunningCommandlet() && !FApp::IsUnattended() &&
        PlainFile(Project()) && Receiver.Target==TargetKey() && FileHash(Project())==Receiver.Revision &&
        PlainFile(Receiver.Directory/TEXT("session.json")) &&
        FileHash(Receiver.Directory/TEXT("session.json"))==Receiver.Descriptor;
}

static bool SafeKey(const FString& Key)
{
    if(Key.IsEmpty() || Key.Len()>2048 || Key.Contains(TEXT("\\")) || Key.Contains(TEXT(":")) ||
        Key.Contains(TEXT("..")) || Key.Contains(TEXT("//")) || Key.StartsWith(TEXT("/")) ||
        !(Key.EndsWith(TEXT(".uasset")) || Key.EndsWith(TEXT(".umap"))))return false;
    for(TCHAR C:Key)if(C<32)return false;
    return Key.StartsWith(TEXT("Content/")) ||
        (Key.StartsWith(TEXT("Plugins/")) && Key.Contains(TEXT("/Content/")));
}

// Same volume, file index, creation time, size and last-write stamp as FileIdentity on Windows.
static FString FileStamp(const FString& File)
{
    if(!PlainFile(File))return {};
    HANDLE Handle=CreateFileW(*WinPath(File),FILE_READ_ATTRIBUTES,FILE_SHARE_READ|FILE_SHARE_WRITE|FILE_SHARE_DELETE,
        nullptr,OPEN_EXISTING,FILE_FLAG_OPEN_REPARSE_POINT,nullptr);
    if(Handle==INVALID_HANDLE_VALUE)return {};
    BY_HANDLE_FILE_INFORMATION Data{};
    const bool Good=GetFileInformationByHandle(Handle,&Data) && Data.nNumberOfLinks==1 &&
        !(Data.dwFileAttributes&(FILE_ATTRIBUTE_REPARSE_POINT|FILE_ATTRIBUTE_DIRECTORY));
    CloseHandle(Handle);
    if(!Good)return {};
    return FString::Printf(TEXT("%08X-%08X%08X-%08X%08X-%08X%08X-%08X%08X"),
        static_cast<uint32>(Data.dwVolumeSerialNumber),static_cast<uint32>(Data.nFileIndexHigh),
        static_cast<uint32>(Data.nFileIndexLow),static_cast<uint32>(Data.ftCreationTime.dwHighDateTime),
        static_cast<uint32>(Data.ftCreationTime.dwLowDateTime),static_cast<uint32>(Data.ftLastWriteTime.dwHighDateTime),
        static_cast<uint32>(Data.ftLastWriteTime.dwLowDateTime),static_cast<uint32>(Data.nFileSizeHigh),
        static_cast<uint32>(Data.nFileSizeLow));
}

static bool Resolve(const FString& Key,const FString& Stamp,FAssetData& Out)
{
    if(!SafeKey(Key) || Stamp.IsEmpty())return false;
    const FString File=FPaths::GetPath(Project())/Key;
    FString Mount,Actual;
    if(!FPackageName::TryConvertFilenameToLongPackageName(File,Mount) ||
       !FPackageName::IsValidLongPackageName(Mount) || !FPackageName::DoesPackageExist(Mount,&Actual,false) ||
       !FPaths::IsSamePath(File,Actual) || FileStamp(File)!=Stamp)return false;
    auto& Registry=FModuleManager::LoadModuleChecked<FAssetRegistryModule>("AssetRegistry").Get();
    TArray<FAssetData> Entries;
    Registry.GetAssetsByPackageName(FName(*Mount),Entries,true);
    Entries.RemoveAll([](const FAssetData& A){return !A.IsValid() || A.IsRedirector() || !A.IsTopLevelAsset();});
    if(Entries.Num()!=1)return false;
    Out=Entries[0];
    return true;
}

static bool Select(const FString& Text)
{
    TSharedPtr<FJsonObject> Message;
    auto Reader=TJsonReaderFactory<>::Create(Text);
    if(!FJsonSerializer::Deserialize(Reader,Message) || !Message || !Bound())return false;
    FString Session,Target,Verb,Id;
    int64 Until=0;
    const int64 Now=FDateTime::UtcNow().ToUnixTimestamp();
    const TArray<TSharedPtr<FJsonValue>>* Rows=nullptr;
    if(Message->Values.Num()!=6 || !Message->TryGetStringField(TEXT("Session"),Session) || Session!=Receiver.Key ||
       !Message->TryGetStringField(TEXT("Project"),Target) || Target!=Receiver.Target ||
       !Message->TryGetStringField(TEXT("Action"),Verb) || Verb!=TEXT("select") ||
       !Message->TryGetStringField(TEXT("Id"),Id) || !Identifier(Id) ||
       !Message->TryGetNumberField(TEXT("Expires"),Until) || Until<=Now || Until>Now+10 ||
       !Message->TryGetArrayField(TEXT("Items"),Rows) || !Rows || Rows->IsEmpty() || Rows->Num()>24)return false;
    TArray<FAssetData> Picked;
    TSet<FName> Seen;
    for(const auto& Value:*Rows)
    {
        const TSharedPtr<FJsonObject>* Item=nullptr;
        FString Key,Stamp;
        FAssetData Data;
        if(!Value || !Value->TryGetObject(Item) || !Item || !Item->IsValid() || (*Item)->Values.Num()!=2 ||
           !(*Item)->TryGetStringField(TEXT("Key"),Key) || !(*Item)->TryGetStringField(TEXT("Stamp"),Stamp) ||
           !Resolve(Key,Stamp,Data) || Seen.Contains(Data.PackageName))return false;
        Seen.Add(Data.PackageName);
        Picked.Add(Data);
    }
    if(FDateTime::UtcNow().ToUnixTimestamp()>=Until)return false;
    FModuleManager::LoadModuleChecked<FContentBrowserModule>("ContentBrowser").Get().SyncBrowserToAssets(Picked);
    return true;
}

static bool Tick(float)
{
    auto& Channel=Receiver.Navigation;
    if(!Channel.TryLock())return true;
    if(Channel.State(0)==1)
    {
        const int32 Size=Channel.Length(0);
        bool Ok=false;
        if(Size>0 && Size<=FNavigationChannel::Slot-8)
        {
            const FUTF8ToTCHAR Converted(reinterpret_cast<const ANSICHAR*>(Channel.View+8),Size);
            Ok=Select(FString(Converted.Length(),Converted.Get()));
        }
        Channel.State(0)=Ok?2:3;
    }
    const int32 State=Channel.State(Reverse);
    const bool Failed=State==3 || (State==1 && FDateTime::UtcNow().ToUnixTimestamp()>=SentUntil);
    if(Failed || State==2)Channel.State(Reverse)=0;
    Channel.Unlock();
    if(Failed)FMessageDialog::Open(EAppMsgType::Ok,FText::FromString(TEXT("拾景未定位。请检查连接、资料库授权与扫描状态。 / Check the SceneTrove connection, scope and scan.")));
    return true;
}

static void Send(FAssetData Data,bool Pack)
{
    FString File;
    const FString Root=FPaths::GetPath(Project())+TEXT("/");
    if(!Bound() || !FPackageName::DoesPackageExist(Data.PackageName.ToString(),&File,false))return;
    File=FPaths::ConvertRelativePathToFull(File);
    FPaths::NormalizeFilename(File);
    FPaths::CollapseRelativeDirectories(File);
    if(!File.StartsWith(Root))return;
    const FString Key=File.Mid(Root.Len());
    const FString Stamp=FileStamp(File);
    FAssetData Current;
    if(!Resolve(Key,Stamp,Current) || Current.GetSoftObjectPath()!=Data.GetSoftObjectPath())return;
    auto Item=MakeShared<FJsonObject>();
    Item->SetStringField(TEXT("Key"),Key);
    Item->SetStringField(TEXT("Stamp"),Stamp);
    auto Message=MakeShared<FJsonObject>();
    const int64 Until=FDateTime::UtcNow().ToUnixTimestamp()+9;
    Message->SetStringField(TEXT("Session"),Receiver.Key);
    Message->SetStringField(TEXT("Project"),Receiver.Target);
    Message->SetStringField(TEXT("Action"),Pack?TEXT("pack"):TEXT("asset"));
    Message->SetStringField(TEXT("Id"),FGuid::NewGuid().ToString(EGuidFormats::Digits).ToLower());
    Message->SetNumberField(TEXT("Expires"),static_cast<double>(Until));
    Message->SetArrayField(TEXT("Items"),{MakeShared<FJsonValueObject>(Item)});
    FString Payload;
    auto Writer=TJsonWriterFactory<>::Create(&Payload);
    if(!FJsonSerializer::Serialize(Message,Writer))return;
    FTCHARToUTF8 Encoded(*Payload);
    auto& Channel=Receiver.Navigation;
    if(Encoded.Length()>Reverse-8 || !Channel.TryLock())return;
    const bool Ready=Channel.State(Reverse)==0;
    if(Ready)
    {
        FMemory::Memcpy(Channel.View+Reverse+8,Encoded.Get(),Encoded.Length());
        Channel.Length(Reverse)=Encoded.Length();
        SentUntil=Until;
        Channel.State(Reverse)=1;
    }
    Channel.Unlock();
    if(!Ready)FMessageDialog::Open(EAppMsgType::Ok,FText::FromString(TEXT("请等待上一次定位完成。 / Navigation is busy.")));
}

static TSharedRef<::FExtender> Menu(const TArray<FAssetData>& Assets)
{
    auto Result=MakeShared<::FExtender>();
    if(Receiver.Key.IsEmpty() || Assets.Num()!=1 || Assets[0].IsRedirector())return Result;
    Result->AddMenuExtension(TEXT("CommonAssetActions"),EExtensionHook::After,nullptr,
        FMenuExtensionDelegate::CreateLambda([Data=Assets[0]](FMenuBuilder& Builder)
        {
            Builder.AddMenuEntry(FText::FromString(TEXT("在拾景中定位 / Show in SceneTrove")),FText::GetEmpty(),
                FSlateIcon(),FUIAction(FExecuteAction::CreateStatic(&Send,Data,false)));
            Builder.AddMenuEntry(FText::FromString(TEXT("在拾景查看所属资产包 / Show pack in SceneTrove")),FText::GetEmpty(),
                FSlateIcon(),FUIAction(FExecuteAction::CreateStatic(&Send,Data,true)));
        }));
    return Result;
}
}

static bool HandleArchive(const FString& Path)
{
    if(Native::IsNative(Path))return Native::Confirm(Path);
    FPlan Task;
    if(!ReadArchive(Path,Task))return false;
    const bool FreshTarget=Task.CanCreate();
    const FString Approval=FString::Printf(TEXT("%s\n%s\n%s + %s  ->  %s\n%s\n%s\n%s"),
        *FPaths::GetProjectFilePath(),*Path,*Task.MeshName,*Task.TextureName,*Task.MaterialName,
        *Task.Folder,*Task.Operation,FreshTarget?TEXT("Import and save new assets? / 确认新增并保存？"):
        TEXT("Verify and locate the saved assets? / 核对并定位已有资源？"));
    if(FMessageDialog::Open(EAppMsgType::YesNo,FText::FromString(Approval))!=EAppReturnType::Yes)return true;
    return ReceiveApproved(Task,FreshTarget);
}

// Only the content browser receives this hook. Ordinary files and scene views retain
// their native behavior. The drop is an intent, not permission to import.
static bool TransferFile(const TSharedPtr<FDragDropOperation>& Operation,FString& File)
{
    if(!Operation || !Operation->IsOfType<FExternalDragOperation>())return false;
    auto Drop=StaticCastSharedPtr<FExternalDragOperation>(Operation);
    if(!Drop->HasFiles() || Drop->GetFiles().Num()!=1)return false;
    File=Drop->GetFiles()[0];
    FPaths::NormalizeFilename(File);
    const FString Parent=FPaths::GetPath(File);
    const FString Archive=FPaths::GetCleanFilename(Parent);
    const FString Connection=FPaths::GetCleanFilename(FPaths::GetPath(Parent));
    return FPaths::GetCleanFilename(File)==TEXT("SceneTroveArchive.json") &&
        Archive.StartsWith(TEXT("Archive-")) && Identifier(Archive.RightChop(8)) &&
        Connection.StartsWith(TEXT("SceneTroveSession-")) && Identifier(Connection.RightChop(15));
}

static bool RootOnly(const TArray<FName>& Folders)
{
    if(Folders.Num()!=1)return false;
    const FString Path=Folders[0].ToString();
    return Path==TEXT("/Game") || Path==TEXT("/All/Game");
}

static bool ReviewDrop(const FString& File,const TArray<FName>& Folders,FPlan& Task)
{
    if(!RootOnly(Folders) || Receiver.Key.IsEmpty() ||
        !FPaths::IsSamePath(FPaths::GetPath(FPaths::GetPath(File)),Receiver.Directory))return false;
    if(Native::IsNative(File))
    {
        Native::FBatch Batch;
        return Native::Review(File,Batch);
    }
    return ReadArchive(File,Task);
}

using FExtender=FAssetViewDragAndDropExtender;
static bool Hover(const FExtender::FPayload& Payload)
{
    FString Request;
    return TransferFile(Payload.DragDropOp,Request);
}

static bool DropRequest(const FExtender::FPayload& Payload)
{
    FString Request;
    if(!TransferFile(Payload.DragDropOp,Request))return false;
    if(!IsInGameThread() || IsRunningCommandlet() || FApp::IsUnattended() || !GIsEditor)return true;
    FPlan Preview;
    if(!Payload.CollectionSources.IsEmpty() || !ReviewDrop(Request,Payload.PackagePaths,Preview) || !HandleArchive(Request))
        FMessageDialog::Open(EAppMsgType::Ok,FText::FromString(TEXT("未导入。请检查连接、操作号和内容根目录。 / Stopped. Check the connection, operation and Content root.")));
    return true;
}

static FDelegateHandle DropHandle,ContextHandle,NavigationHandle;
static void RegisterLanding()
{
    auto& BrowserModule=FModuleManager::LoadModuleChecked<FContentBrowserModule>("ContentBrowser");
    Navigation::TickHandle=FTSTicker::GetCoreTicker().AddTicker(FTickerDelegate::CreateStatic(&Navigation::Tick),0.15f);
    auto Locate=FContentBrowserMenuExtender_SelectedAssets::CreateStatic(&Navigation::Menu);
    NavigationHandle=Locate.GetHandle();
    BrowserModule.GetAllAssetViewContextMenuExtenders().Add(MoveTemp(Locate));
    auto Collect=FContentBrowserMenuExtender_SelectedAssets::CreateStatic(&Native::ReturnMenu);
    ContextHandle=Collect.GetHandle();
    BrowserModule.GetAllAssetViewContextMenuExtenders().Add(MoveTemp(Collect));
    auto Drop=FExtender::FOnDropDelegate::CreateStatic(&DropRequest);
    DropHandle=Drop.GetHandle();
    BrowserModule.GetAssetViewDragAndDropExtenders().Emplace(MoveTemp(Drop),FExtender::FOnDragOverDelegate::CreateStatic(&Hover));
}

static void RemoveLanding()
{
    FTSTicker::GetCoreTicker().RemoveTicker(Navigation::TickHandle);
    Receiver.Disconnect();
    if(ContextHandle.IsValid())
    {
        if(auto* Module=FModuleManager::GetModulePtr<FContentBrowserModule>("ContentBrowser"))
            Module->GetAllAssetViewContextMenuExtenders().RemoveAll([](const FContentBrowserMenuExtender_SelectedAssets& Entry){
                return Entry.GetHandle()==ContextHandle || Entry.GetHandle()==NavigationHandle;
            });
        ContextHandle.Reset();
    }
    if(DropHandle.IsValid())
    {
        if(auto* Module=FModuleManager::GetModulePtr<FContentBrowserModule>("ContentBrowser"))
            Module->GetAssetViewDragAndDropExtenders().RemoveAll([](const FExtender& Extension){
                return Extension.OnDropDelegate.GetHandle()==DropHandle;
            });
        DropHandle.Reset();
    }
}

static void Choose()
{
    if(!IsInGameThread() || IsRunningCommandlet() || FApp::IsUnattended() || !GIsEditor ||
        FPaths::GetProjectFilePath().IsEmpty())return;
    auto* Desktop=FDesktopPlatformModule::Get();
    TArray<FString> Files;
    if(!Desktop || !Desktop->OpenFileDialog(nullptr,TEXT("拾景 · 选择已授权的归档 / Choose an approved transfer"),
        Receiver.Directory,TEXT("SceneTroveArchive.json"),TEXT("SceneTrove|SceneTroveArchive.json"),0,Files) || Files.Num()!=1)return;
    if(!HandleArchive(FPaths::ConvertRelativePathToFull(Files[0])))
        FMessageDialog::Open(EAppMsgType::Ok,FText::FromString(TEXT("Stopped. Review names, rights, input, project and receipts before retrying. / 已停止。请核对名称、许可、输入、工程与回执，勿重复发送。")));
}

static FAutoConsoleCommand Receive(TEXT("SceneTrove.Receive"),TEXT("Review a selected static FBX/PNG or native package transfer."),FConsoleCommandDelegate::CreateStatic(&Choose));
}

class FSceneTroveExchangeModule final : public IModuleInterface
{
public:
    void StartupModule() override
    {
        SceneTroveExchange::RegisterLanding();
        UE_LOG(LogTemp,Display,TEXT("SceneTrove Bridge exchange loaded"));
    }
    void ShutdownModule() override {SceneTroveExchange::RemoveLanding();}
};
IMPLEMENT_MODULE(FSceneTroveExchangeModule,SceneTroveBridge)
