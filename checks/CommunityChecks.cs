// Build against the actual published business assembly. No fixtures, credentials or data folders.
using SceneTrove.Modules.Catalog.Domain;
using SceneTrove.Modules.Validation.Domain;
using SceneTrove.Modules.Search.Domain;

static void Check(bool ok, string name)
{
    if (!ok) throw new InvalidOperationException(name);
}
Check(CatalogPaths.Stem("模型/Seat.glb") == "Seat", "name");
Check(CatalogPaths.Extension("模型/Floor.v2/Seat.GLB") == "glb", "case");
Check(CatalogPaths.Within("Room","Room/Seat.glb") && !CatalogPaths.Within("Room","Room2/Seat.glb"), "boundary");
Check(NumericCheck.Outcome(20,800,true,null) == "unknown", "unknown");
Check(NumericCheck.Outcome(20,800,true,0) == "low", "zero");
Check(NumericCheck.Outcome(20,800,true,800) == "ok", "inclusive");
Check(!NumericCheck.Admits("widthMm",800,20), "range");
ReciprocalRankFusion.Input[] rows = [
    new("a", 0.2f, null, null, null), new("a", 0.8f, null, null, null),
    new("b", 0.8f, null, null, 1000), new("c", 0.1f, null, null, -1000)
];
var ranks = ReciprocalRankFusion.Combine(rows, default);
Check(ranks.Count == 3 && ranks["a"].Document == 1 && ranks["b"].Document == 1, "tie");
Check(ranks["c"].Document == 3 && ranks["c"].Text == 2, "deduplicate");
Check(ranks["a"].Total == 1d/61 && ranks["b"].Total == 2d/61, "independent lanes");
using var source = new CancellationTokenSource();
source.Cancel();
try
{
    ReciprocalRankFusion.Combine(rows,source.Token);
    throw new InvalidOperationException("cancellation");
}
catch (OperationCanceledException) { }
Console.WriteLine("PASS 11 managed checks");
