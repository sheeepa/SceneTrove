using SceneTrove.Kernel;
using SceneTrove.Modules.Catalog.Contracts;
using static SceneTrove.Adapters.Formats.FormatInputs;

namespace SceneTrove.Adapters.Formats;

internal sealed class CompanionReads(FormatFile primary, IFormatInputs inputs,FormatDependency[]? allowed=null)
{
    readonly List<FormatDependency> references = [];
    readonly HashSet<string> materials = new(StringComparer.Ordinal);
    readonly Dictionary<string, FormatFile?> seen = new(StringComparer.Ordinal);
    long remaining = TotalLimit - primary.Bytes;
    int requests;

    static bool Allowed(string extension, string role) => role switch
    {
        "buffer" => extension == "BIN",
        "material" => extension == "MTL",
        "image" or "baseColor" or "metalRough" or "normal" or "roughness" or "metallic" or "height"
            or "opacity" or "occlusion" or "specular" or "emissive" => extension is "JPEG" or "PNG" or "TGA" or "EXR" or "HDR",
        _ => false
    };

    internal async Task AnswerAsync(FormatPipe pipe, WorkerMessage request, CancellationToken ct)
    {
        if (++requests > 128 || request.Key is not { } key || request.Role is not { } role ||
            request.Owner is not { } owner || owner != primary.Key && !materials.Contains(owner))
            throw new ReadFailure("invalid_format_response");
        if (!Key(key) || !Allowed(Format(key), role) || key == primary.Key ||
            role == "material" && (owner != primary.Key || Format(primary.Key) != "OBJ") ||
            role == "buffer" && Format(primary.Key) is not ("glTF" or "GLB"))
        {
            await pipe.ReplyAsync("blocked", [], ct).ConfigureAwait(false);
            return;
        }
        var source = await inputs.FindAsync(key, ct).ConfigureAwait(false);
        if(allowed!=null && (source==null || !allowed.Any(d=>d.Available && d.Key==key &&
            (d.OwnerKey??primary.Key)==owner && d.Bytes==source.Bytes && d.Sha256==source.Sha256)))
            throw new ReadFailure("stale_snapshot");
        if (seen.TryGetValue(key, out var previous) && previous != source)
            throw new ReadFailure("source_changed");
        seen[key] = source;
        if (source == null)
        {
            references.Add(new(role, key, false, null, null, owner));
            await pipe.ReplyAsync("missing", [], ct).ConfigureAwait(false);
            return;
        }
        Check(source);
        if (source.Key != key) throw new ReadFailure("source_changed");
        if (source.Bytes > remaining || source.Bytes > FileLimit)
        {
            await pipe.ReplyAsync("budget", [], ct).ConfigureAwait(false);
            return;
        }
        var data = await VerifiedAsync(inputs, source, ct).ConfigureAwait(false);
        remaining -= data.Length;
        if (role == "material") materials.Add(key);
        references.Add(new(role, key, true, source.Sha256, source.Bytes, owner));
        await pipe.ReplyAsync("ready", data, ct).ConfigureAwait(false);
    }

    internal async Task<FormatDependency[]> FinishAsync(CancellationToken ct)
    {
        foreach (var pair in seen)
        {
            ct.ThrowIfCancellationRequested();
            if (await inputs.FindAsync(pair.Key, ct).ConfigureAwait(false) != pair.Value)
                throw new ReadFailure("source_changed");
        }
        return references.ToArray();
    }
}
