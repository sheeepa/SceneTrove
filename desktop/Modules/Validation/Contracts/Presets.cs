namespace SceneTrove.Modules.Validation.Contracts;
public sealed record PresetRule(string Field, uint Min, uint Max, bool Required);
public sealed record PresetChallenge(string Token, long Scope, long Catalog, long Generation);
public sealed record PresetValues(PresetChallenge Context, PresetRule[] Rules, Dictionary<string,uint?> Values);
public sealed record PresetResult(PresetChallenge Context, string[] States);
public sealed record PresetRecord(string Id, string Publisher, uint Version, string Document, string Digest,
    bool Enabled, long Generation, int Failures);
public sealed record PresetHistory(string Id,string AssetId,string Revision,string Operation,long Generation,string Result);
