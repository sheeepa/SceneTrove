using SceneTrove.Kernel;
using SceneTrove.Modules.Relations.Contracts;
using SceneTrove.Modules.Relations.Domain;

namespace SceneTrove.Modules.Relations.Application;

internal sealed partial class RelationIndex
{
    public RepairLayout Plan(AssetReference root, Relocation[] choices, CancellationToken ct)
    {
        var first = Require(root);
        if (choices.Length > RelationKeys.MaxChoices || choices.Any(c => c == null) ||
            choices.DistinctBy(c => (c.Owner, c.Role, c.TargetKey)).Count() != choices.Length)
            throw new ReadFailure("invalid_input");
        foreach (var choice in choices) { Require(choice.Owner); Require(choice.Candidate); }
        if (RelationKeys.Unreal(first.RelativePath)) return new([], [], ["host_required"]);
        // An external FBX or GLB may carry other unverified paths. Only inspect it, never rewrite it.
        if (RelationKeys.Extension(first.RelativePath) is not ("obj" or "gltf")) return new([], [], ["advice_only"]);
        if (source.Truncated) return new([], [], ["incomplete"]);
        var byEdge = choices.ToDictionary(c => (c.Owner, c.Role, c.TargetKey));
        var used = new HashSet<Relocation>();
        var destinations = new Dictionary<string, RepairFile>(StringComparer.OrdinalIgnoreCase);
        var stack = new HashSet<AssetReference>();
        var references = new List<ReferenceCheck>();
        var problems = new HashSet<string>(StringComparer.Ordinal);
        long total = 0;

        void Add(RelationFact current, string key)
        {
            ct.ThrowIfCancellationRequested();
            if (incomplete.Contains(current.Asset)) { problems.Add("incomplete"); return; }
            if (!current.Online) { problems.Add("offline"); return; }
            if (!current.CanCopy) { problems.Add("copy_not_approved"); return; }
            if (!RelationKeys.Safe(key) || !RelationKeys.Safe(current.RelativePath))
            { problems.Add("unsafe_path"); return; }
            if (stack.Contains(current.Asset)) { problems.Add("cycle"); return; }
            if (destinations.TryGetValue(key.Normalize(), out var existing))
            {
                if (existing.Source != current.Asset || existing.Key != key) problems.Add("name_conflict");
                return;
            }
            if (current.Bytes is not > 0 || !RelationKeys.Digest(current.Sha256))
            { problems.Add("unknown_file"); return; }
            if (current.Bytes > RelationKeys.MaxFile || current.Bytes > RelationKeys.MaxBytes - total ||
                destinations.Count >= RelationKeys.MaxChoices)
            { problems.Add("over_budget"); return; }

            total += current.Bytes.Value;
            destinations.Add(key.Normalize(), new(current.Asset, key, current.Bytes.Value, current.Sha256!.ToLowerInvariant()));
            stack.Add(current.Asset);
            foreach (var arc in outgoing[current.Asset])
            {
                if (references.Count >= RelationKeys.MaxEdges) { problems.Add("over_budget"); break; }
                if (!RelationKeys.Reusable(arc.Key)) { problems.Add("unsupported_reference"); continue; }
                RelationFact choice;
                if (arc.State == "resolved" && arc.To is { } id)
                {
                    choice = Current[id];
                    if (!RelationKeys.Same(choice.Sha256, arc.Expected)) { problems.Add("unknown_file"); continue; }
                }
                else if (arc.State == "missing")
                {
                    if (!byEdge.TryGetValue((arc.From, arc.Role, arc.Key), out var replacement))
                    {
                        problems.Add(Candidates(arc).Count(x => x.Allowed) switch
                        { 0 => "missing", 1 => "confirm_candidate", _ => "ambiguous" });
                        continue;
                    }
                    choice = Current[replacement.Candidate];
                    if (!CandidateAllowed(choice, arc) || !Candidates(arc).Any(c => c.File.Asset == choice.Asset))
                    { problems.Add("candidate_mismatch"); continue; }
                    used.Add(replacement);
                }
                else { problems.Add(arc.State); continue; }
                string target;
                try { target = RelationKeys.Rebase(current.RelativePath, arc.Key, key); }
                catch (ReadFailure) { problems.Add("unsafe_path"); continue; }
                references.Add(new(key, arc.Role, target));
                Add(choice, target);
            }
            stack.Remove(current.Asset);
        }

        Add(first, first.RelativePath);
        if (used.Count != choices.Length) problems.Add("unused_choice");
        if (used.Count == 0 && problems.Count == 0) problems.Add("no_repair");
        return new(destinations.Values.ToArray(), references.ToArray(), problems.Order().ToArray());
    }
}
