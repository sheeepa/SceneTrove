using System.Buffers.Binary;
using System.IO.Hashing;
using System.Text;
using StbImageSharp;

namespace SceneTrove.SceneWorker;

// Read just the editor summary, index and thumbnail tables. No object deserialization,
// package loading, disk or module resolution. Large packages arrive as verified ranges.
internal sealed class UnrealTables(long length,Func<long,int,byte[]> read,string key)
{
    const int MaxTable=4<<20;
    static readonly UnicodeEncoding Utf16=new(false,false,true);
    static readonly HashSet<string> Tags=["NativeParentClass","ParentClass","GeneratedClass","BlueprintType",
        "Triangles","Materials","LODs","ApproxSize","NumVertices","NaniteEnabled"];
    readonly string stem=Path.GetFileNameWithoutExtension(key);
    readonly bool external=key.Split('/').Any(x=>x.Equals("__ExternalActors__",StringComparison.OrdinalIgnoreCase)
        ||x.Equals("__ExternalObjects__",StringComparison.OrdinalIgnoreCase));
    readonly SortedSet<string> hard=new(StringComparer.Ordinal),soft=new(StringComparer.Ordinal),meshes=new(StringComparer.Ordinal);
    readonly Dictionary<string,string> tags=new(StringComparer.Ordinal);
    string engine="",raw="",registered="",exported="";
    int ue4,ue5,end,floor,thumbnail,registry,depends,components,registrations,names,imports,exports;
    bool scripted;
    (int Count,int Offset) nameTable,importTable,exportTable,softTable;

    static void Require(bool ok)
    {
        if(!ok)throw new InvalidDataException();
    }

    sealed class Table(byte[] bytes) : BinaryReader(new MemoryStream(bytes,false))
    {
        public int At
        {
            get=>checked((int)BaseStream.Position);
            set { Require(value>=0 && value<=BaseStream.Length); BaseStream.Position=value; }
        }
        public void Skip(int n)=>At=checked(At+n);
        public int Count(int max=262144)
        {
            int n=ReadInt32();
            Require(n>=0 && n<=max);
            return n;
        }
        public (int,int) Pair()=>(Count(),Count(int.MaxValue));
        public string Text(int max=8192)
        {
            int n=ReadInt32();
            if(n==0)return "";
            Require(n>=-max && n<=max);
            int size=n<0?-2*n:n;
            Require(size<=BaseStream.Length-At);
            var value=(n<0?(Encoding)Utf16:Encoding.Latin1).GetString(ReadBytes(size));
            Require(value.Length>0 && value.IndexOf('\0')==value.Length-1);
            return value[..^1];
        }
    }

    void Header()
    {
        using var r=new Table(read(0,(int)Math.Min(length,96<<10)));
        Require(r.ReadUInt32()==0x9e2a83c1);
        int original=r.ReadInt32(),legacy=(original&255)-256;
        Require(legacy is >=-9 and <=-5 && (original==legacy || legacy==-9));
        r.Skip(4);
        ue4=r.ReadInt32();
        ue5=legacy<=-8?r.ReadInt32():0;
        r.Skip(4);
        Require(ue4 is >=459 and <=522 && ue5 is 0 or >=1000 and <=1018);
        if(ue5>=1016){r.Skip(20);end=r.ReadInt32();}
        int versions=r.Count(4096);
        for(int i=0;i<versions;i++){r.Skip(20);if(legacy==-5)r.Text();}
        if(ue5<1016)end=r.ReadInt32();
        Require(end>0 && end<=length);
        raw=r.Text();
        Require((r.ReadUInt32()&0x80000200)==0);
        nameTable=r.Pair();
        if(ue5>=1008)r.Skip(8);
        if(ue4>=516)r.Text();
        r.Skip(8);
        exportTable=r.Pair();
        importTable=r.Pair();
        if(ue5>=1015)r.Skip(16);
        if(ue5>=1014)r.Skip(4);
        depends=r.Count(int.MaxValue);
        softTable=r.Pair();
        if(ue4>=510)r.Skip(4);
        thumbnail=r.Count(end-1);
        floor=r.At;
        Require(floor<=end);
        // A partial registry must not invalidate an independently bounded thumbnail.
        try
        {
            if(ue5>=1018)r.Skip(8);
            if(ue5<1016)r.Skip(16);
            if(ue4>=518)r.Skip(ue4<520?32:16);
            r.Skip(r.Count(4096)*8);
            int major=r.ReadUInt16(),minor=r.ReadUInt16(),patch=r.ReadUInt16();
            r.Skip(4); r.Text(); r.Skip(10); r.Text();
            r.Skip(4); Require(r.ReadInt32()==0); r.Skip(4);
            int extra=r.Count(4096);
            for(int i=0;i<extra;i++)r.Text();
            if(legacy>-7)Require(r.ReadInt32()==0);
            int offset=r.Count(end-1);
            Require(r.At<=end);
            registry=offset;floor=r.At;
            if(major is 4 or 5)engine=$"{major}.{minor}.{patch}";
        }
        catch(Exception e) when(Invalid(e)) { }
    }

    static bool Invalid(Exception e)=>e is EndOfStreamException or InvalidDataException or OverflowException or DecoderFallbackException;

    Table Section(int start,int cap=MaxTable)
    {
        Require(start>=floor && start<end);
        int stop=end;
        foreach(int next in new[]{nameTable.Offset,importTable.Offset,exportTable.Offset,depends,softTable.Offset,registry,thumbnail})
            if(next>start && next<stop)stop=next;
        return new(read(start,Math.Min(stop-start,cap)));
    }

    static bool Package(string s)=>s.StartsWith('/') && s.LastIndexOf('/')>0 &&
        !s.Any(char.IsControl) && s[1..].Split('/').All(p=>p.Length>0 && p.IndexOfAny(['.','\\',':','<','>','"','|','*','?'])<0);
    void Add(string path,bool weak=false)
    {
        if(path is "" or "None")return;
        Require(Package(path) && hard.Count+soft.Count<=16384);
        (weak?soft:hard).Add(path);
    }

    void ReadTables()
    {
        Require(nameTable.Count>0 && exportTable.Count>0 && importTable.Count<=65536);
        using var table=Section(nameTable.Offset);
        string[] text=new string[nameTable.Count];
        for(int i=0;i<text.Length;i++){text[i]=table.Text();if(ue4>=504)table.Skip(4);}
        names=text.Length;
        int budget=MaxTable;
        string Name(Table r)
        {
            string label=text[r.Count(names-1)];
            int suffix=r.Count(int.MaxValue);
            Require(label.Length<=1024 && (budget-=label.Length)>=0);
            return suffix==0?label:$"{label}_{suffix-1}";
        }
        int Link(Table r)
        {
            int v=r.ReadInt32();
            Require(v>=-importTable.Count && v<=exportTable.Count);
            return v;
        }
        string[] imported=new string[importTable.Count+1];
        var packages=new HashSet<int>();
        List<(int Outer,string Owner)> used=[];
        if(importTable.Count!=0)
        {
            using var src=Section(importTable.Offset);
            for(int i=1;i<imported.Length;i++)
            {
                string module=Name(src),type=Name(src);
                if(module.StartsWith("/Script/",StringComparison.Ordinal))Add(module);
                int outer=Link(src);
                string name=imported[i]=Name(src);
                if(type=="Package" && outer==0){packages.Add(i);Add(name);}
                string owner=ue4>=520?Name(src):"";
                if(type=="StaticMesh" && module=="/Script/Engine")used.Add((outer,owner));
                Add(owner);
                if(ue5>=1003)src.Count(1);
            }
        }
        imports=importTable.Count;
        foreach(var (outer,owner) in used)
        {
            string path=outer<0 && packages.Contains(-outer)?imported[-outer]:owner;
            if((owner is "" or "None" || owner==path) && hard.Contains(path))meshes.Add(path);
        }
        if(softTable.Count>0)
        {
            using var refs=Section(softTable.Offset);
            for(int i=0;i<softTable.Count;i++)Add((ue4>=514?Name(refs):refs.Text()).Split('.')[0],true);
        }
        var bytes=depends-exportTable.Offset;
        int stride=bytes/exportTable.Count;
        Require(bytes<=MaxTable && stride is >=56 and <=176 && bytes%exportTable.Count==0);
        using var dest=Section(exportTable.Offset,bytes);
        Require(dest.BaseStream.Length==bytes);
        var entries=new (int Class,int Outer,string Name)[exportTable.Count];
        for(int i=0;i<entries.Length;i++)
        {
            dest.At=i*stride;
            int cls=Link(dest);
            Link(dest);
            if(ue4>=508)Link(dest);
            entries[i]=(cls,Link(dest),Name(dest));
        }
        exports=entries.Length;
        foreach(var entry in entries)
        {
            if(entry.Class==0)continue;
            string type=entry.Class<0?imported[-entry.Class]:entries[entry.Class-1].Name;
            if(entry.Outer==0 && stem.Equals(entry.Name,StringComparison.OrdinalIgnoreCase))
            {
                Require(exported.Length==0);
                exported=type;
            }
            if(type is "StaticMeshComponent" or "InstancedStaticMeshComponent" or
                "HierarchicalInstancedStaticMeshComponent" or "SplineMeshComponent")components++;
            if(type.StartsWith("K2Node_",StringComparison.Ordinal) && type!="K2Node_Event")scripted=true;
        }
    }

    void Registry()
    {
        using var r=Section(registry,2<<20);
        if(ue4>=521)r.Skip(8);
        registrations=r.Count(4096);
        for(int i=0;i<registrations;i++)
        {
            var name=r.Text();
            var cls=r.Text();
            bool keep=name.Equals(stem,StringComparison.OrdinalIgnoreCase) || external && registrations==1;
            if(keep){Require(registered.Length==0);registered=cls;}
            int count=r.Count(32768);
            for(int n=0;n<count;n++)
            {
                string k=r.Text(),value=r.Text(1048576);
                if(keep && Tags.Contains(k))Require(value.Length<=8192 && tags.TryAdd(k,value));
            }
        }
    }

    string? ClassTag(string k)
    {
        string text=tags.GetValueOrDefault(k,"");
        if(text.StartsWith('/' ) && !text.Contains('\''))return text;
        var parts=text.Split('\'');
        return parts is ["Class" or "/Script/CoreUObject.Class" or "BlueprintGeneratedClass" or
            "/Script/Engine.BlueprintGeneratedClass",var path,""] && path.StartsWith('/')?path:null;
    }
    string Classify(string status)=>status switch
    {
        "levelOwned"=>"levelObject",
        "matched"=>exported switch
        {
            "StaticMesh"=>"staticMesh",
            "Blueprint" when components>=2 && tags.GetValueOrDefault("BlueprintType")=="BPTYPE_Normal" &&
                ClassTag("NativeParentClass") is "/Script/Engine.Actor" or "/Script/Engine.StaticMeshActor" &&
                ClassTag("ParentClass")!=null && ClassTag("GeneratedClass")?.EndsWith("_C",StringComparison.Ordinal)==true &&
                meshes.Count>0=>"blueprint",
            "Blueprint"=>"blueprintClass","World"=>"map",
            "Material" or "MaterialInstance" or "MaterialInstanceConstant" or "MaterialFunction" or
            "MaterialFunctionMaterialLayer" or "MaterialFunctionMaterialLayerInstance" or "MaterialParameterCollection"=>"material",
            "Texture" or "TextureCube" or "Texture2D" or "Texture2DArray" or "TextureRenderTarget2D" or "RuntimeVirtualTexture"=>"texture",
            "Skeleton"=>"skeleton","SkeletalMesh"=>"skeletalMesh","ObjectRedirector"=>"redirector",
            "AnimSequence" or "AnimMontage" or "BlendSpace" or "BlendSpace1D" or "AnimBlueprint" or "PoseAsset"=>"animation",
            _=>"other"
        },
        _=>"unverified"
    };

    public (CatalogFacts Facts,SourcePixels? Cover) Inspect(bool preview)
    {
        string status;
        bool valid=false;
        try{Header();valid=true;}catch(Exception e) when(Invalid(e)){ }
        if(valid)
        {
            bool decoded=true,listed=true;
            try{ReadTables();}catch(Exception e) when(Invalid(e)){decoded=false;}
            try{Registry();}catch(Exception e) when(Invalid(e)){listed=false;}
            status=!decoded?"incompleteTables":!listed?"incompleteRegistry":external?"levelOwned":
                registered.Length==0 || exported.Length==0?"objectMismatch":
                registered.Split('.').Last()==exported?"matched":"classConflict";
        }
        else
        {
            status="unsupportedHeader";
            engine=raw="";ue4=ue5=0;
        }
        var kind=Classify(status);
        bool measured=kind is "staticMesh" or "skeletalMesh";
        uint? Number(string k)=>measured && uint.TryParse(tags.GetValueOrDefault(k),System.Globalization.NumberStyles.None,
            System.Globalization.CultureInfo.InvariantCulture,out uint n) && n>0?n:null;
        int?[] axes=[null,null,null];
        string[] parts=tags.GetValueOrDefault("ApproxSize","").Trim().Split('x','X','×');
        if(measured && parts.Length==3 && parts.All(s=>s.Length is >0 and <=10 && s.All(char.IsAsciiDigit)))
            for(int i=0;i<3;i++)if(int.TryParse(parts[i],out int n) && n is >0 and <=int.MaxValue/10)axes[i]=10*n;
        string reason=preview?valid?"noTable":status:"notRequested";
        SourcePixels? pixels=null;
        if(valid && preview && thumbnail!=0)
        {
            reason="noMatchingPreview";
            try{pixels=Preview(ref reason);}
            catch(Exception e) when(e is not (OutOfMemoryException or CatalogFailure)){ }
        }
        var meta=new {raw,registered,exported,engine,ue4,ue5,names,imports,exports,registrations,
            hard,soft,components,scripted,tags,meshes};
        return (new(status,"ue",kind,engine,axes.Any(v=>v!=null)?"cm":"","Z+",axes,null,Number("Triangles"),
            null,Number("Materials"),Number("LODs"),[],meta,reason),pixels);
    }

    SourcePixels? Preview(ref string reason)
    {
        if(thumbnail<=floor)return null;
        using var r=new Table(read(thumbnail,Math.Min(512<<10,end-thumbnail)));
        int count=r.Count(1024);
        for(int i=0;i<count;i++)
        {
            string cls=r.Text(),name=r.Text();
            int pos=r.ReadInt32();
            if(cls=="" || name.Contains('.') || name.Contains(':') || !name.Equals(stem,StringComparison.OrdinalIgnoreCase) ||
                pos<floor || pos>=thumbnail-12)continue;
            reason="noValidPixels";
            using var head=new Table(read(pos,12));
            int w=head.ReadInt32(),signed=head.ReadInt32(),h=Math.Abs(signed),n=head.Count(8<<20);
            Require(w is >0 and <=2048 && h is >0 and <=2048 && n>0 && pos+12L+n<=thumbnail);
            byte[] data=read(pos+12,n);
            if(signed<0)Require(data.AsSpan().StartsWith((ReadOnlySpan<byte>)[255,216,255]) && data.AsSpan().EndsWith((ReadOnlySpan<byte>)[255,217]));
            else ValidatePng(data);
            using var stream=new MemoryStream(data,false);
            var info=ImageInfo.FromStream(stream)??throw new InvalidDataException();
            Require(w==info.Width && h==info.Height);
            stream.Position=0;
            var image=ImageResult.FromStream(stream,ColorComponents.RedGreenBlue);
            Require(image.Width==w && image.Height==h && image.Data.Length==w*h*3);
            int step=(Math.Max(w,h)+511)/512;
            int width=(w+step-1)/step,height=(h+step-1)/step;
            byte[] result=new byte[width*height*3];
            for(int y=0;y<height;y++)
            for(int x=0;x<width;x++)
            {
                // UE editor thumbnails store BGR triplets, unlike a user-supplied image.
                int src=3*(x+y*w)*step,dst=3*(x+y*width);
                result[dst]=image.Data[src+2];
                result[dst+1]=image.Data[src+1];
                result[dst+2]=image.Data[src];
            }
            reason="embedded";
            return new(new(width,height,8,false,"unknown","rgb8"),result);
        }
        return null;
    }

    static void ValidatePng(ReadOnlySpan<byte> raw)
    {
        Require(raw.StartsWith((ReadOnlySpan<byte>)[137,80,78,71,13,10,26,10]));
        raw=raw[8..];
        for(int k=0;k<512 && raw.Length>=12;k++)
        {
            int n=BinaryPrimitives.ReadInt32BigEndian(raw);
            Require(n>=0 && n<=raw.Length-12 && Crc32.HashToUInt32(raw.Slice(4,n+4))==
                BinaryPrimitives.ReadUInt32BigEndian(raw.Slice(8+n)));
            if(raw.Slice(4,4).SequenceEqual("IEND"u8)){Require(n==0 && raw.Length==12);return;}
            raw=raw[(12+n)..];
        }
        throw new InvalidDataException();
    }
}
