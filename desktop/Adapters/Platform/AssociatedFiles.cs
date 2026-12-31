using System.Runtime.InteropServices;
using SceneTrove.Kernel;

namespace SceneTrove.Adapters.Platform;

// The standard Windows chooser owns application selection. No executable, parameters,
// environment expansion, extension registration or command string can be supplied.
public static class AssociatedFiles
{
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct OpenAsInfo
    {
        [MarshalAs(UnmanagedType.LPWStr)] public string File;
        public IntPtr Class;
        public uint Flags;
    }

    [DllImport("shell32.dll",ExactSpelling=true,CharSet=CharSet.Unicode)]
    static extern int SHOpenWithDialog(IntPtr parent,ref OpenAsInfo options);

    public static bool Supported(string path)=>OperatingSystem.IsWindows() && Path.IsPathFullyQualified(path) &&
        path.Length is >=4 and <=32760 && path[1]==':' && path.IndexOf(':',2)<0 &&
        !path.Any(char.IsControl) && Path.GetExtension(path).ToLowerInvariant() is
        ".png" or ".jpg" or ".jpeg" or ".tga" or ".hdr" or ".exr" or ".glb" or ".gltf" or ".fbx" or ".obj";

    public static bool Choose(IntPtr owner,string approved)
    {
        if(owner==IntPtr.Zero || !Supported(approved) || FileIdentity.Plain(approved,true)!=approved)
            throw new ReadFailure("unsafe_path");
        const uint Execute=4,HideRegistration=32;
        var request=new OpenAsInfo {File=approved,Class=IntPtr.Zero,Flags=Execute|HideRegistration};
        int status=SHOpenWithDialog(owner,ref request);
        if(status==unchecked((int)0x800704c7))return false;
        if(status<0)throw new ReadFailure("not_available");
        return status==0;
    }
}
