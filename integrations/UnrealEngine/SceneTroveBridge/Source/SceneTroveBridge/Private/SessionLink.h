#pragma once

// The descriptor advertises one explicitly chosen exchange directory, never the absolute project path.
// Only this editor owns the first byte of the lease. The OS releases it on process exit.
namespace SceneTroveExchange
{
static FString Project();

static FString TargetKey()
{
    const FString Path=Project().Replace(TEXT("/"),TEXT("\\")).ToLower();
    FTCHARToUTF8 Text(*Path);
    TArray<uint8> Bytes;
    Bytes.Append(reinterpret_cast<const uint8*>(Text.Get()),Text.Length());
    return ContentHash(Bytes);
}

struct FSessionLink
{
    FString Key,Directory,Descriptor,Target,Revision;
    HANDLE Lease=INVALID_HANDLE_VALUE;

    void Disconnect()
    {
        if(Lease!=INVALID_HANDLE_VALUE)CloseHandle(Lease);
        Lease=INVALID_HANDLE_VALUE;
        Key.Reset();
        Directory.Reset();
        Target.Reset();
        Descriptor.Reset();
        Revision.Reset();
    }

    ~FSessionLink(){Disconnect();}

    bool Connect(const FString& Parent)
    {
        if(Lease!=INVALID_HANDLE_VALUE || !PlainFile(Parent) || !PlainFile(Project()) ||
            FPaths::IsUnderDirectory(Parent,FPaths::GetPath(Project())) ||
            FPaths::IsSamePath(Parent,FPaths::GetPath(Project())))return false;
        const FString Session=FGuid::NewGuid().ToString(EGuidFormats::Digits).ToLower();
        FString Root=Parent/(TEXT("SceneTroveSession-")+Session);
        if(!CreateDirectoryW(*Root,nullptr) || !PlainFile(Root))return false;
        auto Info=MakeShared<FJsonObject>();
        Target=TargetKey();
        Revision=FileHash(Project());
        if(!Digest(Target) || !Digest(Revision))return false;
        Info->SetNumberField(TEXT("Protocol"),1);
        Info->SetStringField(TEXT("Session"),Session);
        Info->SetStringField(TEXT("Name"),FPaths::GetCleanFilename(Project()));
        Info->SetStringField(TEXT("Project"),Target);
        Info->SetStringField(TEXT("Host"),TEXT("ue"));
        Info->SetStringField(TEXT("Version"),FEngineVersion::Current().ToString(EVersionComponent::Patch));
        Info->SetStringField(TEXT("Preset"),TEXT("ue-static-v2"));
        const FString Lock=Root/TEXT("session.lock");
        Lease=CreateFileW(*Lock,GENERIC_READ|GENERIC_WRITE,FILE_SHARE_READ,nullptr,CREATE_NEW,
            FILE_ATTRIBUTE_NORMAL|FILE_FLAG_OPEN_REPARSE_POINT,nullptr);
        if(Lease==INVALID_HANDLE_VALUE)return false;
        DWORD Count=0;
        OVERLAPPED Byte{};
        const FString Tag=TEXT("1")+Session;
        FTCHARToUTF8 Data(*Tag);
        const FString PublicFile=Root/TEXT("session.json");
        if(Data.Length()!=33 || !WriteFile(Lease,Data.Get(),33,&Count,nullptr) || Count!=33 ||
            !FlushFileBuffers(Lease) || !LockFileEx(Lease,LOCKFILE_EXCLUSIVE_LOCK|LOCKFILE_FAIL_IMMEDIATELY,0,1,0,&Byte) ||
            !SaveNew(PublicFile,Info) || !PlainFile(PublicFile) || !Digest(Descriptor=FileHash(PublicFile)))
        {
            Disconnect();
            return false;
        }
        Directory=Root;
        Key=Session;
        return true;
    }

    bool Accepts(const TSharedPtr<FJsonObject>& Record,const FString& File,const FString& Operation) const
    {
        if(Lease==INVALID_HANDLE_VALUE || !Identifier(Operation) || !PlainFile(Project()) ||
            FileHash(Project())!=Revision || TargetKey()!=Target ||
            !FPaths::IsSamePath(File,Directory/(TEXT("Archive-")+Operation)/TEXT("SceneTroveArchive.json")) ||
            !PlainFile(Directory/TEXT("session.json")) || FileHash(Directory/TEXT("session.json"))!=Descriptor)return false;
        const TSharedPtr<FJsonObject>* Binding=nullptr;
        const TSharedPtr<FJsonObject>* Endpoint=nullptr;
        int64 Expiry=0;
        int32 Protocol=0;
        const int64 Now=FDateTime::UtcNow().ToUnixTimestamp();
        if(!Record->TryGetObjectField(TEXT("Binding"),Binding) || !Binding || !Binding->IsValid() ||
            !(*Binding)->TryGetNumberField(TEXT("ExpiresUtc"),Expiry) || Expiry<=Now || Expiry>Now+300 ||
            !(*Binding)->TryGetObjectField(TEXT("Endpoint"),Endpoint) || !Endpoint || !Endpoint->IsValid() ||
            !(*Endpoint)->TryGetNumberField(TEXT("Protocol"),Protocol) || Protocol!=1)return false;
        auto Equal=[&](const TCHAR* Field,const FString& Value)
        {
            FString Text;
            return (*Endpoint)->TryGetStringField(Field,Text) && Text==Value;
        };
        return Equal(TEXT("Session"),Key) && Equal(TEXT("Project"),Target) && Equal(TEXT("Host"),TEXT("ue")) &&
            Equal(TEXT("Version"),TEXT("5.9.0")) && Equal(TEXT("Preset"),TEXT("ue-static-v2")) &&
            Equal(TEXT("Name"),FPaths::GetCleanFilename(Project()));
    }
};

static FSessionLink Receiver;

static void ConnectEditor()
{
    if(!IsInGameThread() || IsRunningCommandlet() || FApp::IsUnattended() || !GIsEditor || !PlainFile(Project()))return;
    if(!Receiver.Key.IsEmpty())
    {
        FMessageDialog::Open(EAppMsgType::Ok,FText::FromString(TEXT("当前连接 / Connected: ")+Receiver.Key.Left(8)+
            TEXT("\n")+Receiver.Directory+TEXT("\nSceneTrove.Disconnect")));
        return;
    }
    auto* Desktop=FDesktopPlatformModule::Get();
    FString Parent;
    if(!Desktop || !Desktop->OpenDirectoryDialog(nullptr,TEXT("拾景 · 选择独立交换目录 / Choose the private exchange folder"),
            TEXT(""),Parent))return;
    Parent=FPaths::ConvertRelativePathToFull(Parent);
    const FString Details=FString::Printf(TEXT("%s\n%s\n公布本次接收会话？导入仍需确认。\nAdvertise this session? Confirm imports separately."),
        *Project(),*Parent);
    if(FMessageDialog::Open(EAppMsgType::YesNo,FText::FromString(Details))!=EAppReturnType::Yes)return;
    if(Receiver.Connect(Parent))
        FMessageDialog::Open(EAppMsgType::Ok,FText::FromString(TEXT("拾景 · SceneTrove ")+Receiver.Key.Left(8)+TEXT("\n")+Parent));
    else FMessageDialog::Open(EAppMsgType::Ok,FText::FromString(TEXT("无法连接，请检查目录。 / Check the exchange directory.")));
}

static void DisconnectEditor(){Receiver.Disconnect();}
static FAutoConsoleCommand OpenLink(TEXT("SceneTrove.Connect"),TEXT("Enable a temporary connection for this project."),FConsoleCommandDelegate::CreateStatic(&ConnectEditor));
static FAutoConsoleCommand CloseLink(TEXT("SceneTrove.Disconnect"),TEXT("Close the current project connection."),FConsoleCommandDelegate::CreateStatic(&DisconnectEditor));
}
