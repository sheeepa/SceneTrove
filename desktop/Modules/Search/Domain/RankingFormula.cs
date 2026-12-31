namespace SceneTrove.Modules.Search.Domain;

// Same scoped normalization, corroboration, rejection and refinement as semantic-v1.
// Inputs contain numeric evidence only. Language and asset names do not affect these rules.
public static class RankingFormula
{
    public enum Verdict { Keep, Forbidden, Unknown }
    public readonly record struct Signals(float? Document, float? Picture, float? Margin);
    public readonly record struct Lane(int Count, float Mean, float Deviation)
    {
        public float Z(float? score) => score == null ? 0 : (score.Value - Mean) / Deviation;
        public static Lane Of(IEnumerable<float?> scores)
        {
            var values = scores.OfType<float>().ToArray();
            int n = Math.Max(values.Length, 1);
            float mean = (float)(values.Sum(x => (double)x) / n);
            float variance = (float)(values.Sum(x => (double)(x - mean) * (x - mean)) / n);
            return new(values.Length, mean, Math.Max(1e-6f, MathF.Sqrt(variance)));
        }
    }

    public static float Dot(ReadOnlySpan<float> a, ReadOnlySpan<float> b)
    {
        if (a.Length != 768 || b.Length != 768) throw new ArgumentException("invalid_embedding");
        Span<float> lanes = stackalloc float[16];
        lanes.Clear();
        for (int i = 0; i < a.Length; i += 16)
            for (int j = 0; j < 16; j++) lanes[j] += a[i+j] * b[i+j];
        float result = 0;
        foreach (var lane in lanes) result += lane;
        if (!float.IsFinite(result) || Math.Abs(result) > 1.003f) throw new ArgumentException("invalid_embedding");
        return result;
    }

    public static float Score(Signals signal, Lane docs, Lane images, bool corroborated)
    {
        float doc = docs.Z(signal.Document);
        float pic = images.Z(signal.Picture);
        if (images.Count == 0) return doc;
        if (docs.Count == 0) return pic;
        if (!corroborated) return (doc + 3f * pic) * 0.25f;
        float high = signal.Picture == null ? doc : Math.Max(doc, pic);
        return ((doc + pic) * 0.5f + high) * 0.5f;
    }

    public static (Verdict Verdict, bool Present) Assess(Signals signal, float score, float peak, int count,
        Lane docs, Lane images, bool corroborated, bool byImage)
    {
        if (signal.Margin is <= 0) return (Verdict.Forbidden, false);
        if (signal.Margin is < 0.012f) return (Verdict.Unknown, false);
        bool supported = signal.Document >= 0.695f || signal.Picture >= 0.615f;
        if (!corroborated)
        {
            bool insufficient = count >= 32 && score < Math.Max(peak * 0.42f, 1.5f) || !byImage && !supported;
            return insufficient ? (Verdict.Unknown, false) : (Verdict.Keep, true);
        }
        bool pair = signal.Picture.HasValue && signal.Document.HasValue &&
            docs.Count >= 32 && images.Count >= 32 && docs.Deviation > 1e-6f && images.Deviation > 1e-6f;
        float d = docs.Z(signal.Document);
        float p = images.Z(signal.Picture);
        float? agreement = pair ? Math.Min(d, p) : null;
        if (pair && d < 5 && (d + 3 * p) * 0.25f < Math.Max(peak * 0.42f, 1.5f)
            || !(supported || agreement >= 3) || score < Math.Max(peak * 0.6f, 1.5f)
            || score < peak * 0.8f && agreement < 0.5f)
            return (Verdict.Unknown, false);
        return (Verdict.Keep, signal.Document >= 0.695f || signal.Picture >= 0.64f || agreement >= 4);
    }

    public static float[] Refine(float[] scores, Signals[] signals, float[] subjects, bool corroborated)
    {
        float mean = subjects.Sum() / subjects.Length;
        float spread = MathF.Sqrt(subjects.Sum(s => (s - mean) * (s - mean)) / subjects.Length);
        float? d = signals.Average(s => s.Document);
        float? p = signals.Average(s => s.Picture);
        return scores.Select((score, i) => corroborated && !(signals[i].Document >= d && signals[i].Picture >= p)
            ? score : score + Math.Clamp((subjects[i] - mean - Math.Max(0.01f, spread)) * 2, 0, 0.2f)).ToArray();
    }

    public static int[] Spread(float[] scores, Func<int,int,float> similarity)
    {
        float[] remaining = [.. scores];
        var order = new int[scores.Length];
        for (int i = 0; i < scores.Length; i++)
        {
            int best = 0;
            for (int j = 1; j < remaining.Length; j++)
                if (remaining[j] > remaining[best]) best = j;
            order[i] = best;
            remaining[best] = float.NegativeInfinity;
            for (int j = 0; j < scores.Length; j++)
                if (float.IsFinite(remaining[j])) remaining[j] = Math.Min(remaining[j],
                    scores[j] - 4 * Math.Max(0, similarity(best, j) - 0.8f));
        }
        return order;
    }
}
