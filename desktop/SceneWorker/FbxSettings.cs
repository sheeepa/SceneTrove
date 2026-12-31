using System.Globalization;
using System.Text;

namespace SceneTrove.SceneWorker;

// Clay supplies geometry and transforms. Its normalized model omits the authored
// unit declaration. Read only the global settings needed to distinguish missing
// physical scale from an explicit centimetre. Never decode arrays or objects here.
internal static class FbxSettings
{
    static readonly HashSet<string> Fields=["UpAxis","UpAxisSign","UnitScaleFactor","FrontAxis","CoordAxis"];
    public static (string Version,double? Millimetres,string Basis) Read(byte[] bytes,List<Label> objects)
    {
        var fields=new Dictionary<string,double>(StringComparer.Ordinal);
        bool binary=bytes.AsSpan().StartsWith("Kaydara FBX Binary  \0\u001a\0"u8);
        int version;
        try{version=binary?Binary(bytes,fields,objects):Text(bytes,fields,objects);}
        catch(Exception e) when(e is InvalidDataException or OverflowException or EndOfStreamException)
        {throw new CatalogFailure("badFbx");}
        if(version is <7100 or >7700)throw new CatalogFailure("unsupportedVersion");
        double? unit=fields.TryGetValue("UnitScaleFactor",out double s)?s*10:null;
        if(unit.HasValue && !(unit>=1e-6 && unit<=1e8))throw new CatalogFailure("invalidUnit");
        string basis="";
        if(fields.TryGetValue("UpAxis",out var up) && fields.TryGetValue("UpAxisSign",out var sign))
        {
            if(up is not (0 or 1 or 2) || sign is not (-1 or 1) ||
                fields.TryGetValue("FrontAxis",out var front) && (front==up || front is not (0 or 1 or 2)) ||
                fields.TryGetValue("CoordAxis",out var side) && (side==up || side is not (0 or 1 or 2) ||
                    fields.TryGetValue("FrontAxis",out var f) && side==f))
                throw new CatalogFailure("invalidAxis");
            basis="XYZ"[(int)up]+(sign>0?"+":"-")+" → Z+";
        }
        return ($"{version} {(binary?"BIN":"ASCII")}",unit,basis);
    }

    static int Text(byte[] bytes,Dictionary<string,double> fields,List<Label> objects)
    {
        using var file=new StreamReader(new MemoryStream(bytes,0,Math.Min(1<<20,bytes.Length),false));
        int version=0;
        bool settings=false;
        while(file.ReadLine() is {} raw)
        {
            var line=raw.Trim();
            if(line.StartsWith("Objects:",StringComparison.Ordinal))settings=false;
            if(line.StartsWith("Model:",StringComparison.Ordinal) && line.Split('"') is [_,var name,_,"Mesh",..])
                objects.Add(new("node",name.StartsWith("Model::",StringComparison.Ordinal)?name[7..]:name));
            if(line.StartsWith("FBXVersion:",StringComparison.Ordinal))int.TryParse(line[11..],out version);
            if(line.StartsWith("GlobalSettings:",StringComparison.Ordinal))settings=true;
            if(!settings || !line.StartsWith("P:",StringComparison.Ordinal))continue;
            var parts=line[2..].Split(',',6);
            string key=parts[0].Trim().Trim('"');
            if(!Fields.Contains(key))continue;
            if(parts.Length<5 || !double.TryParse(parts[4],NumberStyles.Float,CultureInfo.InvariantCulture,out var value) ||
                !fields.TryAdd(key,value))throw new InvalidDataException();
        }
        return version;
    }

    static int Binary(byte[] bytes,Dictionary<string,double> fields,List<Label> objects)
    {
        using var file=new BinaryReader(new MemoryStream(bytes,false));
        file.BaseStream.Position=23;
        int version=file.ReadInt32(),header=version>=7500?25:13;
        if(version is <7100 or >7700)throw new CatalogFailure("unsupportedVersion");
        long Word()=>version>=7500?file.ReadInt64():file.ReadUInt32();
        int budget=8192;
        void Visit(long end,int level)
        {
            while(file.BaseStream.Position<=end-header)
            {
                if(--budget<0)throw new OverflowException();
                long next=Word();
                if(next==0)break;
                long count=Word(),size=Word();
                string name=Encoding.ASCII.GetString(file.ReadBytes(file.ReadByte()));
                long valueEnd=checked(file.BaseStream.Position+size);
                if(size<0 || next<valueEnd || next>end)throw new InvalidDataException();
                if(level==3 && name=="Model" && count>=3 && file.ReadByte()=='L')
                {
                    file.ReadInt64();
                    string TakeName()
                    {
                        if(file.ReadByte()!='S')throw new InvalidDataException();
                        int n=file.ReadInt32();
                        if(n is <0 or >8192 || file.BaseStream.Position+n>valueEnd)throw new InvalidDataException();
                        return Encoding.UTF8.GetString(file.ReadBytes(n)).Split('\0')[0];
                    }
                    var label=TakeName();
                    if(TakeName()=="Mesh")objects.Add(new("node",label));
                }
                if(level==2 && name=="P" && count>=5)
                {
                    string Field()
                    {
                        if(file.ReadByte()!='S')throw new InvalidDataException();
                        int n=file.ReadInt32();
                        if(n is <0 or >4096 || file.BaseStream.Position+n>valueEnd)throw new InvalidDataException();
                        return Encoding.ASCII.GetString(file.ReadBytes(n));
                    }
                    var key=Field();
                    if(Fields.Contains(key))
                    {
                        Field();Field();Field();
                        double number=file.ReadByte() switch
                        {
                            (byte)'I'=>file.ReadInt32(),(byte)'L'=>file.ReadInt64(),(byte)'F'=>file.ReadSingle(),
                            (byte)'D'=>file.ReadDouble(),_=>throw new InvalidDataException()
                        };
                        if(file.BaseStream.Position>valueEnd || !fields.TryAdd(key,number))throw new InvalidDataException();
                    }
                }
                if(level==0 && name=="GlobalSettings" || level==1 && name=="Properties70")
                {
                    file.BaseStream.Position=valueEnd;
                    Visit(next,level+1);
                }
                if(level==0 && name=="Objects")
                {
                    file.BaseStream.Position=valueEnd;
                    Visit(next,3);
                    break;
                }
                file.BaseStream.Position=next;
            }
        }
        Visit(bytes.Length,0);
        return version;
    }
}
