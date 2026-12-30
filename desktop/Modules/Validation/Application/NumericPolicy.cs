using Shijing.Kernel;
using Shijing.Modules.Validation.Contracts;
using Shijing.Modules.Validation.Domain;

namespace Shijing.Modules.Validation.Application;

public sealed class NumericPolicy : INumericPolicy
{
    public bool Admits(string field, uint low, uint high) => NumericCheck.Admits(field, low, high);

    public string Evaluate(string field, uint low, uint high, bool required, uint? value)
    {
        if (!Admits(field, low, high)) throw new ReadFailure("invalid_input");
        return NumericCheck.Outcome(low, high, required, value);
    }
}
