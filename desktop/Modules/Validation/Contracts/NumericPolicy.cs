namespace SceneTrove.Modules.Validation.Contracts;

public interface INumericPolicy
{
    bool Admits(string field, uint low, uint high);
    string Evaluate(string field, uint low, uint high, bool required, uint? value);
}
