using SceneTrove.ApplicationContracts;
using SceneTrove.Kernel;
using SceneTrove.Modules.Validation.Contracts;

namespace SceneTrove.UseCases;

public sealed class OrganizationChecks(INumericPolicy policy) : INumericChecks
{
    void Validate(NumericRule[] rules)
    {
        if (rules is not { Length: >= 1 and <= 7 } ||
            rules.Any(r => r == null || !policy.Admits(r.Field, r.Low, r.High)) ||
            rules.DistinctBy(r => r.Field, StringComparer.Ordinal).Count() != rules.Length)
            throw new ReadFailure("invalid_input");
    }

    NumericReading Read(NumericRule rule, uint? value) => new(rule.Field, value, rule.Low, rule.High,
        policy.Evaluate(rule.Field, rule.Low, rule.High, rule.Required, value));

    public NumericReading[] Check(NumericRule[] rules, IReadOnlyDictionary<string, uint?> measurements)
    {
        Validate(rules);
        if (measurements == null || measurements.Count > 7 || measurements.Keys.Any(k => !policy.Admits(k, 0, 0)))
            throw new ReadFailure("invalid_input");
        return rules.Select(r => Read(r, measurements.GetValueOrDefault(r.Field))).ToArray();
    }

    // Only the response from the trusted preset worker is accepted here. It has
    // already validated permissions, input bindings, digest and ordered readings.
    public NumericReading[] Verify(NumericRule[] rules, NumericReading[] previous, bool useManaged = true)
    {
        Validate(rules);
        if (previous == null || previous.Length != rules.Length) throw new ReadFailure("invalid_input");
        var verified = new NumericReading[rules.Length];
        for (int i = 0; i < rules.Length; i++)
        {
            var (rule, reading) = (rules[i], previous[i]);
            if (reading == null || (rule.Field, rule.Low, rule.High) != (reading.Field, reading.Low, reading.High)
                || reading.Status is not ("ok" or "high" or "low" or "unknown" or "skip"))
                throw new ReadFailure("invalid_input");
            // Rollback keeps the established Core as the only evaluator.
            verified[i] = useManaged ? Read(rule, reading.Value) : reading;
            if (verified[i] != reading) throw new ReadFailure("rule_mismatch");
        }
        return verified;
    }
}
