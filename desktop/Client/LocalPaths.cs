namespace SceneTrove.Client;

internal static class LocalPaths
{
    internal static void ValidateLocal(string path)
    {
        if(!Path.IsPathFullyQualified(path) || Path.GetPathRoot(path) is not {Length:3} drive ||
           !char.IsAsciiLetter(drive[0]) || drive[1]!=':' || path.AsSpan(2).Contains(':') ||
           !String.Equals(Path.GetFullPath(path),path,StringComparison.OrdinalIgnoreCase) ||
           new DriveInfo(drive).DriveType is not (DriveType.Fixed or DriveType.Removable))
            throw new IOException(TextOf("请使用本机磁盘上的完整路径。"));
        for(var item=new DirectoryInfo(path);item!=null;item=item.Parent)
            if(item.LinkTarget!=null || item.Exists && item.Attributes.HasFlag(FileAttributes.ReparsePoint))
                throw new IOException(TextOf("请使用实际目录，不能经过链接。"));
    }
}
