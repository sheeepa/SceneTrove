using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using SceneTrove.Kernel;
using SceneTrove.Modules.Metadata.Application;
using SceneTrove.Modules.Metadata.Contracts;

namespace SceneTrove.StudioHost;

// Exchange the public terms only. Local redirect history, counts, item aliases and library identity stay local.
internal static class VocabularyFile
{
    sealed record Label(string Path,string[]? Aliases=null,string? Color=null);
    sealed record Document(string[] Categories,Label[] Tags);
    static readonly JsonSerializerOptions Json=new()
    {
        PropertyNamingPolicy=JsonNamingPolicy.SnakeCaseLower,AllowDuplicateProperties=false,
        UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,RespectNullableAnnotations=true,
        RespectRequiredConstructorParameters=true,MaxDepth=8,Encoder=JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        WriteIndented=true
    };
    public static byte[] Export(VocabularyTerm[] terms)
    {
        _=new VocabularyIndex(terms);
        var bytes=JsonSerializer.SerializeToUtf8Bytes(new Document(terms.Where(t=>t.Category).Select(t=>t.Path).ToArray(),
            terms.Where(t=>!t.Category).Select(t=>new Label(t.Path,t.Aliases,t.Color)).ToArray()),Json);
        if(bytes.Length>MetadataTable.MaxBytes)throw new ReadFailure("limit_exceeded");
        return bytes;
    }
    public static VocabularyTerm[] Import(byte[] data,VocabularyTerm[] current)
    {
        try
        {
            var bytes=data.AsSpan();
            if(bytes.StartsWith("\uFEFF"u8))bytes=bytes[3..];
            var value=JsonSerializer.Deserialize<Document>(bytes,Json);
            if(value==null || value.Tags.Any(t=>t==null) || value.Categories.Length+value.Tags.Length>2048)
                throw new ReadFailure("invalid_sheet");
            var terms=value.Categories.Select(p=>VocabularyIndex.Empty(true,p))
                .Concat(value.Tags.Select(t=>new VocabularyTerm(t.Path,false,t.Color,t.Aliases??[],[])))
                .Select(VocabularyIndex.Normalize).ToArray();
            _=new VocabularyIndex(terms);
            var proposed=current.ToList();
            foreach(var t in terms)
            {
                var existing=proposed.FirstOrDefault(a=>t.Category==a.Category &&
                    StringComparer.OrdinalIgnoreCase.Equals(a.Path,t.Path));
                if(existing==null){proposed.Add(t);continue;}
                if(t.Color!=null && existing.Color!=null && existing.Color!=t.Color)throw new ReadFailure("color_conflict");
                proposed[proposed.IndexOf(existing)]=existing with {Color=t.Color??existing.Color,
                    Aliases=existing.Aliases.Concat(t.Aliases).Distinct(StringComparer.OrdinalIgnoreCase).ToArray()};
            }
            return proposed.ToArray();
        }
        catch(JsonException){throw new ReadFailure("invalid_sheet");}
    }
}
