using SceneTrove.ApplicationContracts;
using SceneTrove.Modules.Validation.Application;
using SceneTrove.UseCases;

namespace SceneTrove.Host;

public static class NumericChecks
{
    public static INumericChecks Create() => new OrganizationChecks(new NumericPolicy());
}
