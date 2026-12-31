using SceneTrove.Kernel;
using SceneTrove.Modules.Validation.Contracts;
using SceneTrove.Modules.Validation.Domain;

namespace SceneTrove.Modules.Validation.Application;

public sealed class NumericPolicy : INumericPolicy
{
    public bool Admits(string field, uint low, uint high) => NumericCheck.Admits(field, low, high);

    public string Evaluate(string field, uint low, uint high, bool required, uint? value)
    {
        if (!Admits(field, low, high)) throw new ReadFailure("invalid_input");
        return NumericCheck.Outcome(low, high, required, value);
    }
}
