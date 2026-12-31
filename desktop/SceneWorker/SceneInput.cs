using Prowl.Clay.Importer;

namespace SceneTrove.SceneWorker;

// A logical root cannot fall back to the host's working directory. Only the bound parent can return bytes.
internal sealed class SceneInput : IFileResolver
{
    readonly Func<string,string,string,byte[]> request;
    readonly Dictionary<string,byte[]> files=new(StringComparer.Ordinal);
    readonly HashSet<string> authoredMetal=new(StringComparer.Ordinal);
    string? material;
    int calls;
    public string Name {get;}
    public bool Fbx {get;}
    public List<string> Nodes {get;}=[];
    public Dictionary<string,List<string>> Bindings {get;}=new(StringComparer.Ordinal);
    public bool Refused {get;private set;}
    public bool Unassigned {get;set;}

    public SceneInput(string key,byte[] primary,Func<string,string,string,byte[]> request)
    {
        Fbx=key.EndsWith(".fbx",StringComparison.OrdinalIgnoreCase);
        if(!Fbx && !key.EndsWith(".obj",StringComparison.OrdinalIgnoreCase)) throw new NotSupportedException();
        this.request=request;
        Name=key;
        files.Add(key,primary);
    }

    internal static string ResolveKey(string parent,string relative)
    {
        if (!Program.Safe(parent) || relative.Length is <1 or >4096 || relative.StartsWith('/') ||
            relative.StartsWith('\\') || relative.Contains(':')) throw new CatalogFailure("blockedReference");
        var stack=parent.Split('/').SkipLast(1).ToList();
        foreach(var segment in relative.Replace('\\','/').Split('/'))
        {
            if (segment==".") continue;
            if (segment=="..")
            {
                if(stack.Count==0) throw new CatalogFailure("blockedReference");
                stack.RemoveAt(stack.Count-1);
            }
            else
            {
                if (!Program.Safe(segment)) throw new CatalogFailure("blockedReference");
                stack.Add(segment);
            }
        }
        string key=string.Join('/',stack);
        if(!Program.Safe(key)) throw new CatalogFailure("blockedReference");
        return key;
    }

    public string? Resolve(string source,string raw)
    {
        try
        {
            if(++calls>256 || source!=Name && source!=material) throw new CatalogFailure("blockedReference");
            bool library=raw.EndsWith(".mtl",StringComparison.OrdinalIgnoreCase);
            if (library && Fbx) throw new CatalogFailure("blockedReference");
            string owner=library || Fbx?Name:material??throw new CatalogFailure("blockedReference");
            string key=ResolveKey(owner,raw);
            string extension=key[(key.LastIndexOf('.')+1)..].ToLowerInvariant();
            if (key==Name || extension is not ("mtl" or "png" or "jpg" or "jpeg")) throw new NotSupportedException();
            if (!Fbx && !files.ContainsKey(key)) files.Add(key,request(key,library?"material":"image",owner));
            return key;
        }
        catch { Refused=true; throw; }
    }

    // Clay uses a glTF metal default of 1 even on classic Phong MTLs with no metal channel.
    // Read presence only. Keep the library's value for an explicit PBR extension.
    public float Metal(string name,float value)=>Fbx || authoredMetal.Contains(name)?value:0;
    void RecordMetal(byte[] bytes)
    {
        using var reader=new StringReader(System.Text.Encoding.UTF8.GetString(bytes));
        string? name=null;
        while(reader.ReadLine() is {} line)
        {
            var head=line.AsSpan().TrimStart();
            int split=head.IndexOfAny(' ','\t');
            if(split<1)continue;
            var key=head[..split];
            if(key.Equals("newmtl",StringComparison.OrdinalIgnoreCase))
                name=head[(split+1)..].Trim().ToString();
            else if(name!=null && (key.Equals("Pm",StringComparison.OrdinalIgnoreCase) ||
                key.Equals("map_Pm",StringComparison.OrdinalIgnoreCase))) authoredMetal.Add(name);
        }
    }

    public byte[]? Texture(string key,string slot,string role)
    {
        if(!Bindings.TryGetValue(slot,out var roles))Bindings[slot]=roles=[];
        roles.Add(role);
        if(!files.ContainsKey(key))
        {
            if(!Fbx)throw new CatalogFailure("blockedReference");
            if(!Program.Safe(key))throw new CatalogFailure("blockedReference");
            files.Add(key,request(key,role,Name));
        }
        return files[key].Length>0?files[key]:null;
    }
    public bool Exists(string key)=>files.TryGetValue(key,out var data) && data.Length>0;
    public Stream OpenRead(string key)
    {
        if (key!=Name && key.EndsWith(".mtl",StringComparison.OrdinalIgnoreCase))
        {material=key;RecordMetal(ReadAllBytes(key));}
        return new MemoryStream(ReadAllBytes(key),false);
    }
    public byte[] ReadAllBytes(string key)
    {
        if(files.TryGetValue(key,out var data)) return data;
        Refused=true;
        throw new CatalogFailure("blockedReference");
    }
}
