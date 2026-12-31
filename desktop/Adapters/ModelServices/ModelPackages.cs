using System.IO.Compression;
using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using SceneTrove.Kernel;
using SceneTrove.Modules.Models.Contracts;
namespace SceneTrove.Adapters.Models;

internal static class ModelPackages
{
    public const string Weights = "197a32965d4b1105faf060417baa899e193fb73cd401f42ec9295234d5553d79";
    public const string WeightLicense = "Apache-2.0";
    public const string Revision = "f9972ac22e696a105c482202646979e33e4b5a1e";
    public const string CaptionRevision = "52d6c8ffea26cc873ac5ad116f8631268d7eb503";
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        AllowDuplicateProperties = false, PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true, NumberHandling = JsonNumberHandling.Strict, MaxDepth = 12
    };

    public sealed record Spec(string Role, int Format, string Archive, string Seal, long Bytes, int Files, string[] Requires);
    public static byte[] Embedded(string name)
    {
        using var resource = typeof(ModelPackages).Assembly.GetManifestResourceStream("SceneTrove.Models." + name)
            ?? throw new ReadFailure("model_unavailable");
        using var output = new MemoryStream();
        resource.CopyTo(output);
        return output.ToArray();
    }
    public static readonly Spec[] Bundles = JsonSerializer.Deserialize<Spec[]>(Embedded("Components.json"), Json)!;
    public static Spec ByRole(string role) =>
        Bundles.SingleOrDefault(b => b.Role == role) ?? throw new ReadFailure("invalid_input");
    public static readonly byte[] Encoder = Embedded("Encoder.py");
    // Retain the earlier caption-space identifier for comparing saved records, never a worker.
    const string CaptionDigest="c823543b5db2cd5c6cf9bd470ef38804ec07308d733320f26e157c24e32943ef";
    public static byte[] Caption=>throw new ReadFailure("incompatible_model");
    public static byte[] Gpu=>throw new ReadFailure("incompatible_model");

    public static ModelSpace Profile(CustomWeights? custom = null, bool gpu = false)
    {
        const string v1 = "semantic-v1/encode-1|gem|torch-2.9.1+cpu|transformers-5.21.1|fp32|cosine|l2|768|documents-1";
        const string v2 = "semantic-v1/encode-2|gem|torch-2.9.1+cpu|transformers-5.21.1|fp32|cosine|l2|768|documents-2|rgb-exif";
        const string priorEncoder = "490ca899be1076a759e7a82cf88a0c324cae41745e142557637e0ed6295a530a";
        var identity = custom?.Id() ?? "gem";
        string Signature(string adapter, string digest)
        {
            string space = adapter + "|" + ByRole("Search").Seal + "|" + digest + "|" +
                identity + "|" + (custom?.Sha256 ?? Weights);
            if (gpu) space += "|cuda-fp32|" + ByRole("Accelerator").Seal + "|" + ModelFiles.Hash(Gpu);
            return ModelFiles.Hash(Encoding.UTF8.GetBytes(space));
        }
        // The separate, non-shipping accelerator still implements the original recipe.
        var signature = gpu ? Signature(v1, priorEncoder) : Signature(v2, ModelFiles.Hash(Encoder));
        string captions = "caption-1|Q4_K_M|F16|cpu|" + ByRole("Caption").Seal + "|" + CaptionDigest;
        return new(gpu ? "gem.cuda" : identity, gpu ? "EmbeddingGemma 2 · CUDA" : custom?.Name ?? "EmbeddingGemma 2", custom?.Revision ?? Revision,
            custom?.Source ?? "google/embeddinggemma-2", custom?.License ?? WeightLicense,
            signature, ModelFiles.Hash(Encoding.UTF8.GetBytes(captions)), gpu ? null : Signature(v1, priorEncoder));
    }

    public static (Spec Bundle, long Bytes) Identify(string path)
    {
        using var input = ModelFiles.Open(path);
        if (input.Length is < 128 or > 8L << 30) throw new ReadFailure("invalid_model");
        DirectoryBudget(input);
        using var archive = new ZipArchive(input, ZipArchiveMode.Read);
        var head = archive.GetEntry("SHA256SUMS.txt");
        if (head == null || head.Length is < 1 or > 8 * 1024 * 1024) throw new ReadFailure("invalid_model");
        using var manifest = head.Open();
        var raw = new byte[(int)head.Length];
        manifest.ReadExactly(raw);
        var seal = ModelFiles.Hash(raw);
        var spec = Bundles.SingleOrDefault(b => b.Seal == seal) ?? throw new ReadFailure("incompatible_model");
        var expected = Members(spec, raw);
        long bytes = 0;
        foreach (var entry in archive.Entries)
        {
            if (entry == head) continue;
            if (!expected.Remove(entry.FullName) || entry.Length < 0 || entry.Length > spec.Bytes)
                throw new ReadFailure("invalid_model");
            bytes = checked(bytes + entry.Length);
        }
        if (expected.Count != 0 || bytes != spec.Bytes || archive.Entries.Count != spec.Files + 1)
            throw new ReadFailure("invalid_model");
        // This is only the offer. ComponentStore authenticates the entire archive before first extraction.
        return (spec, input.Length);
    }

    // Legacy signed .stpack files have no ZIP comment. Bound the central directory
    // before ZipArchive can materialize an untrusted, very large entry table.
    static void DirectoryBudget(FileStream file)
    {
        Span<byte> tail = stackalloc byte[98];
        file.Position = file.Length - tail.Length;
        file.ReadExactly(tail);
        file.Position = 0;
        var end = tail[76..];
        int count = BinaryPrimitives.ReadUInt16LittleEndian(end[10..]);
        long size = BinaryPrimitives.ReadUInt32LittleEndian(end[12..]);
        long offset = BinaryPrimitives.ReadUInt32LittleEndian(end[16..]);
        if (BinaryPrimitives.ReadUInt32LittleEndian(end) != 0x06054b50 ||
            BinaryPrimitives.ReadUInt32LittleEndian(end[4..]) != 0 || BinaryPrimitives.ReadUInt16LittleEndian(end[20..]) != 0 ||
            BinaryPrimitives.ReadUInt16LittleEndian(end[8..]) != count || !Bundles.Any(b => b.Files + 1 == count) ||
            size is <= 0 or > 4 * 1024 * 1024) throw new ReadFailure("invalid_model");
        if (offset == uint.MaxValue)
        {
            if (BinaryPrimitives.ReadUInt32LittleEndian(tail) != 0x06064b50 ||
                BinaryPrimitives.ReadUInt32LittleEndian(tail[56..]) != 0x07064b50 ||
                BinaryPrimitives.ReadInt64LittleEndian(tail[64..]) != file.Length - 98 ||
                BinaryPrimitives.ReadInt64LittleEndian(tail[24..]) != count ||
                BinaryPrimitives.ReadInt64LittleEndian(tail[32..]) != count ||
                BinaryPrimitives.ReadInt64LittleEndian(tail[40..]) != size ||
                BinaryPrimitives.ReadInt64LittleEndian(tail[48..]) != file.Length - 98 - size)
                throw new ReadFailure("invalid_model");
        }
        else if (offset != file.Length - 22 - size) throw new ReadFailure("invalid_model");
    }

    public static Dictionary<string,string> Members(Spec spec, byte[] manifest)
    {
        if (ModelFiles.Hash(manifest) != spec.Seal) throw new ReadFailure("incompatible_model");
        var rows = Encoding.ASCII.GetString(manifest).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        var expected = rows.ToDictionary(line => line[66..], line => line[..64], StringComparer.Ordinal);
        if (expected.Count != spec.Files || expected.Keys.Distinct(StringComparer.OrdinalIgnoreCase).Count() != spec.Files)
            throw new ReadFailure("invalid_model");
        return expected;
    }
}
