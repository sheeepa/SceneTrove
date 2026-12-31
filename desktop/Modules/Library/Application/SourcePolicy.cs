using SceneTrove.Kernel;
using SceneTrove.Modules.Library.Contracts;
namespace SceneTrove.Modules.Library.Application;

public sealed class SourcePolicy(ISourceFiles files, string home)
{
    public string Validate(string directory, IEnumerable<LinkedRoot> roots, string? previous = null)
    {
        var path = files.LocalFolder(directory);
        if (files.Overlaps(home, path) || roots.Any(r => r.Linked && r.Id != previous && files.Overlaps(path, r.Path)))
            throw new ReadFailure("overlap");
        return path;
    }

    public LinkedRoot Prepare(string folder, LinkedRoot[] roots, string displayName)
    {
        var path = Validate(folder, roots);
        var identity = files.RootIdentity(path);
        if (roots.Any(r => r.Linked && r.Identity == identity)) throw new ReadFailure("overlap");
        return new(Guid.NewGuid().ToString("N"), path, identity, displayName, true, true, true, 1, "ready", 0, 0, 0);
    }
}
