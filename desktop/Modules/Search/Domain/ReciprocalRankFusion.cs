namespace SceneTrove.Modules.Search.Domain;

/// <summary>One vote per visible identity per lane. Scores never cross lane boundaries.</summary>
public static class ReciprocalRankFusion
{
    public const int Window = 200;
    const int Constant = 60;

    public readonly record struct Input(string Id, float? Document, float? Picture, float? Reference, double? Text);
    public readonly record struct Votes(int? Document, int? Picture, int? Reference, int? Text)
    {
        static double Vote(int? rank) => rank is int r ? 1d / (Constant + r) : 0d;
        public double Total => Vote(Document) + Vote(Picture) + Vote(Reference) + Vote(Text);
    }

    public static Dictionary<string,Votes> Combine(Input[] inputs, CancellationToken ct)
    {
        var result = new Dictionary<string,Votes>(StringComparer.Ordinal);
        void Add(Func<Input,double?> score, Func<Votes,int,Votes> assign)
        {
            ct.ThrowIfCancellationRequested();
            // The caller has already selected the best view. This also handles repeated
            // rows in one leg without consuming window slots or casting duplicate votes.
            var best = new Dictionary<string,double>(StringComparer.Ordinal);
            foreach (var row in inputs)
            {
                ct.ThrowIfCancellationRequested();
                if (score(row) is not double value) continue;
                if (!double.IsFinite(value)) throw new ArgumentException("invalid lane");
                if (!best.TryGetValue(row.Id,out var prior) || value > prior) best[row.Id] = value;
            }
            double? previous = null;
            int rank = 0, position = 0;
            foreach (var pair in best.OrderByDescending(x => x.Value).ThenBy(x => x.Key, StringComparer.Ordinal).Take(Window))
            {
                ct.ThrowIfCancellationRequested();
                ++position;
                if (pair.Value != previous) rank = position;
                previous = pair.Value;
                result[pair.Key] = assign(result.GetValueOrDefault(pair.Key), rank);
            }
        }
        Add(x => x.Document, (v,r) => v with { Document = r });
        Add(x => x.Picture, (v,r) => v with { Picture = r });
        Add(x => x.Reference, (v,r) => v with { Reference = r });
        Add(x => x.Text, (v,r) => v with { Text = r });
        return result;
    }
}
