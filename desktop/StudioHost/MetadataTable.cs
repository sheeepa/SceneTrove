using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.VisualBasic.FileIO;
using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;
using SceneTrove.Modules.Search.Application;

namespace SceneTrove.StudioHost;

// A sheet is an interchange of personal metadata only. It never carries terms of use,
// automatic suggestions, operation IDs, executable extensions or local storage paths.
internal sealed record MetadataTable(string[] Headers,string[][] Rows)
{
    internal const int MaxBytes=4<<20;
    internal static readonly string[] Fields=["library_id","asset_id","revision","name","title","category",
        "tags","aliases","rating","color","description","note","fields","clear"];
    static readonly string[] Chinese=["资料库编号","资产编号","修订","原名","展示名","主分类","标签","别名",
        "评分","标记颜色","描述","备注","属性","清空"];
    static readonly UTF8Encoding Utf8=new(false,true);
    static readonly JsonSerializerOptions Json=new()
    {
        PropertyNamingPolicy=JsonNamingPolicy.SnakeCaseLower,AllowDuplicateProperties=false,
        UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,RespectNullableAnnotations=true,
        RespectRequiredConstructorParameters=true,MaxDepth=12,Encoder=JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters={new JsonStringEnumConverter<UserFieldKind>(allowIntegerValues:false)}
    };
    static ReadFailure Invalid()=>new("invalid_sheet");
    internal static string? Standard(string name)
    {
        var key=name.Trim().ToLowerInvariant().Replace(' ','_');
        int index=Array.IndexOf(Chinese,key);
        return index>=0?Fields[index]:Fields.Contains(key)?key:null;
    }

    static string Stringify(object? value)=>value switch
    {
        null=>"",string text=>text,_=>JsonSerializer.Serialize(value,Json)
    };

    static string Quote(string value)
    {
        if(value.TrimStart() is [('=' or '+' or '-' or '@' or '\''),..])value="'"+value;
        return "\""+value.Replace("\"","\"\"")+"\"";
    }
    static string Cell(string value)=>value is ['\'',('=' or '+' or '-' or '@' or '\''),..]?value[1..]:value;

    public static byte[] Export(AssetNotes[] items,IReadOnlyDictionary<AssetReference,string> names,string format)
    {
        if(items.Length is 0 or >128 || format is not ("csv" or "json"))throw Invalid();
        object?[] Values(AssetNotes row)
        {
            string[] clear=(row.ManualFields??[]).Where(k=>k switch
                {"title"=>row.Title==null,"category"=>row.Category==null,"description"=>row.Description==null,_=>false}).ToArray();
            return [row.Asset.LibraryId,row.Asset.AssetId,row.Asset.Revision,names[row.Asset],row.Title,row.Category,
                row.Tags,row.Aliases,row.Rating,row.Color,row.Description,row.Note,row.Fields,clear];
        }
        byte[] bytes;
        if(format=="csv")
        {
            var csv=new StringBuilder("\uFEFF").AppendJoin(',',Fields).Append("\r\n");
            foreach(var row in items)
                csv.AppendJoin(',',Values(row).Select(x=>Quote(Stringify(x)))).Append("\r\n");
            bytes=Utf8.GetBytes(csv.ToString());
        }
        else
        {
            var records=items.Select(row=>Fields.Zip(Values(row)).ToDictionary(p=>p.First,p=>p.Second)).ToArray();
            bytes=JsonSerializer.SerializeToUtf8Bytes(records,Json);
        }
        if(bytes.Length>MaxBytes)throw new ReadFailure("limit_exceeded");
        return bytes;
    }

    public static MetadataTable Parse(byte[] data,string format)
    {
        if(data.Length is 0 or >MaxBytes)throw new ReadFailure("limit_exceeded");
        try
        {
            string text=Utf8.GetString(data).TrimStart('\uFEFF');
            if(text.Contains('\0'))throw Invalid();
            var rows=new List<string[]>();
            string[] columns;
            if(format=="csv")
            {
                using var input=new TextFieldParser(new StringReader(text))
                    {TextFieldType=FieldType.Delimited,HasFieldsEnclosedInQuotes=true,TrimWhiteSpace=false};
                input.SetDelimiters(",");
                columns=input.ReadFields()??throw Invalid();
                while(!input.EndOfData)
                {
                    if(rows.Count>=128)throw new ReadFailure("limit_exceeded");
                    var row=input.ReadFields()??throw Invalid();
                    if(row.Length!=columns.Length)throw Invalid();
                    rows.Add(row.Select(Cell).ToArray());
                }
            }
            else if(format=="json")
            {
                using var doc=JsonDocument.Parse(text,new(){AllowDuplicateProperties=false,MaxDepth=12});
                if(doc.RootElement.ValueKind!=JsonValueKind.Array)throw Invalid();
                if(doc.RootElement.GetArrayLength()>128)throw new ReadFailure("limit_exceeded");
                var entries=doc.RootElement.EnumerateArray().ToArray();
                if(entries.Any(e=>e.ValueKind!=JsonValueKind.Object))throw Invalid();
                columns=entries.SelectMany(e=>e.EnumerateObject().Select(p=>p.Name)).Distinct().Take(33).ToArray();
                if(columns.Length>32)throw Invalid();
                foreach(var row in entries)
                    rows.Add(columns.Select(k=>!row.TryGetProperty(k,out var cell) || cell.ValueKind==JsonValueKind.Null?
                        "":cell.ValueKind==JsonValueKind.String?cell.GetString()!:cell.GetRawText()).ToArray());
            }
            else throw Invalid();
            if(columns.Length is <2 or >32 || rows.Count==0 || columns.Any(k=>string.IsNullOrWhiteSpace(k) ||
                k.Length>128 || k.Any(char.IsControl)) ||
                columns.Select(k=>k.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=columns.Length)
                throw Invalid();
            return new(columns,rows.ToArray());
        }
        catch(Exception e) when(e is JsonException or MalformedLineException or DecoderFallbackException or ArgumentException)
        {throw Invalid();}
    }

    static T[] ArrayField<T>(string? input)
    {
        if(string.IsNullOrWhiteSpace(input))return [];
        if(typeof(T)==typeof(string) && !input.TrimStart().StartsWith('['))
            return input.Split([';', '；', '，', ','],StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries)
                .Cast<T>().ToArray();
        try
        {
            var entries=JsonSerializer.Deserialize<T[]>(input,Json);
            if(entries==null || entries.Length>64 || entries.Any(v=>v==null))throw Invalid();
            return entries;
        }
        catch(JsonException){throw Invalid();}
    }

    static UserField Match(UserField field,AssetNotes existing)
    {
        var known=existing.Fields.FirstOrDefault(f=>StringComparer.OrdinalIgnoreCase.Equals(f.Name,field.Name.Trim()));
        if(known==null)return field;
        if(known.Kind!=field.Kind)throw new ReadFailure("incompatible_field");
        if(field.Kind==UserFieldKind.Choice && !(field.Choices??[]).SequenceEqual(known.Choices??[]))
            throw new ReadFailure("incompatible_field");
        if(field.Kind!=UserFieldKind.Number)return field;
        try
        {
            var value=ConditionPolicy.ConvertField(field.Number??throw Invalid(),field.Unit,known.Unit);
            return field with {Number=value,Unit=known.Unit};
        }
        catch(OverflowException){throw new ReadFailure("incompatible_unit");}
    }

    public Dictionary<AssetReference,MetadataPatch> Map(ColumnBinding[] bindings,AssetNotes[] items,
        IReadOnlyDictionary<AssetReference,string> names)
    {
        if(bindings.Length!=Headers.Length || bindings.Any(b=>b==null) ||
            !bindings.Select(b=>b.Column).SequenceEqual(Headers))throw Invalid();
        var mapped=bindings.Where(b=>b.Field!=null).Select(b=>b.Field!).ToArray();
        if(mapped.Any(k=>!Fields.Contains(k)) || mapped.Distinct().Count()!=mapped.Length)throw Invalid();
        foreach(var binding in bindings)
            if(Standard(binding.Column) is "library_id" or "asset_id" or "revision" && binding.Field!=Standard(binding.Column))
                throw new ReadFailure("identity_required");
        if(mapped.Contains("asset_id")!=mapped.Contains("revision") ||
            !mapped.Contains("asset_id") && !mapped.Contains("name"))throw new ReadFailure("identity_required");
        var updates=new Dictionary<AssetReference,MetadataPatch>();
        foreach(var row in Rows)
        {
            var values=bindings.Select((b,i)=>(b.Field,Value:row[i])).Where(p=>p.Field!=null)
                .ToDictionary(p=>p.Field!,p=>p.Value);
            string? Get(string key)=>values.GetValueOrDefault(key) is {Length:>0} s?s:null;
            var candidates=items.Where(item=>
                (!values.ContainsKey("library_id") || item.Asset.LibraryId==Get("library_id")) &&
                (values.ContainsKey("asset_id")?item.Asset.AssetId==Get("asset_id") && item.Asset.Revision==Get("revision"):
                    StringComparer.OrdinalIgnoreCase.Equals(names[item.Asset],Get("name")))).ToArray();
            if(candidates.Length!=1)throw new ReadFailure(candidates.Length==0?"not_available":"ambiguous_asset");
            var item=candidates[0];
            string[] clear=ArrayField<string>(Get("clear"));
            if(clear.Any(k=>k is not ("title" or "category" or "description" or "rating" or "note" or "color") ||
                Get(k)!=null))throw Invalid();
            string? Scalar(string key)=>clear.Contains(key)?"":Get(key);
            int? stars=clear.Contains("rating")?0:null;
            if(Get("rating") is {} rating)
                stars=int.TryParse(rating,NumberStyles.None,CultureInfo.InvariantCulture,out int value) && value is >=1 and <=5?
                    value:throw Invalid();
            var fields=ArrayField<UserField>(Get("fields")).Select(f=>Match(f,item)).ToArray();
            var change=new MetadataPatch(AddTags:ArrayField<string>(Get("tags")),Aliases:ArrayField<TagAlias>(Get("aliases")),
                Color:Scalar("color"),Rating:stars,Note:Scalar("note"),Fields:fields,Title:Scalar("title"),
                Category:Scalar("category"),Description:Scalar("description"));
            if(!updates.TryAdd(item.Asset,change))throw new ReadFailure("duplicate_asset");
        }
        return updates;
    }
}
