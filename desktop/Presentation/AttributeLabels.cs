using System.Globalization;
using System.Resources;

namespace SceneTrove.Presentation;

public static class AttributeLabels
{
    static readonly ResourceManager Resource=new("SceneTrove.Presentation.AttributeStrings",typeof(AttributeLabels).Assembly);

    public static string Label(string key,params object[] values)
    {
        var culture=CultureInfo.CurrentUICulture;
        string Get(string suffix)=>Resource.GetString(key+suffix,CultureInfo.InvariantCulture)??"";
        string value=Get(InterfaceText.IsEnglish?".en":".zh");
        if(value.Length==0) value=Get(".en");
        if(value.Length==0) throw new MissingManifestResourceException(key);
        return values.Length==0?value:string.Format(culture,value,values);
    }
}
