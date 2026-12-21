// Standalone .NET 10 authoring example. No Shijing assembly, server, database or asset paths.
using System;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Security.Cryptography;
using System.Collections.Generic;

if (args.Length < 1 || args[0] is not ("build" or "simulate"))
    throw new ArgumentException("build <new.sjcheck> <height-mm> <version> or simulate <file.sjcheck> <mm|unknown>");
var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
string Digest(string payload) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(payload)));
if (args[0] == "build" && args.Length == 4)
{
    if (!int.TryParse(args[2],out var maximum) || maximum < 1 || !uint.TryParse(args[3],out var version) || version == 0)
        throw new ArgumentException("Positive height and version required.");
    // Change the fields and limits here, then publish a higher version.
    var checks = new[] {
        new Rule("heightMm",1,maximum,true),
        new Rule("triangles",1,120000,false),
        new Rule("widthPx",1,4096,false)
    };
    string recipe = JsonSerializer.Serialize(checks,options);
    var manifest = new {
        id="example.height-check", publisher="example.studio", version, major=1, minor=0, minHost=1, maxHost=1,
        platform="windows-x64", entry="builtin:validate-v1", capabilities=new[]{"validate"},
        permissions=new[]{"measurements"}, dependencies=Array.Empty<string>(), recipe, sha256=Digest(recipe)
    };
    using var output = new FileStream(args[1],FileMode.CreateNew,FileAccess.Write,FileShare.None);
    JsonSerializer.Serialize(output,manifest,options);
    Console.WriteLine("Created validation package. Inspect and enable it in Shijing.");
}
else if (args[0] == "simulate" && args.Length == 3)
{
    using var input = new FileStream(args[1],FileMode.Open,FileAccess.Read,FileShare.Read);
    if (input.Length>32768) throw new InvalidDataException();
    using var manifest=JsonDocument.Parse(input);
    var root=manifest.RootElement;
    var recipe=root.GetProperty("recipe").GetString()!;
    if (root.GetProperty("sha256").GetString()!=Digest(recipe) || root.GetProperty("major").GetInt32()!=1 ||
        root.GetProperty("entry").GetString()!="builtin:validate-v1") throw new InvalidDataException();
    var values = new Dictionary<string,int?> {["heightMm"]=args[2]=="unknown"?null:int.Parse(args[2])};
    foreach(var rule in JsonSerializer.Deserialize<Rule[]>(recipe,options)!)
    {
        int? value=values.GetValueOrDefault(rule.Field);
        string code=!value.HasValue?(rule.Required?"unknown":"skip"):
            value<rule.Min?"low":value>rule.Max?"high":"ok";
        Console.WriteLine(rule.Field+" "+code);
    }
}
else throw new ArgumentException("Check arguments.");

sealed record Rule(string Field,int Min,int Max,bool Required);
