using Shijing.ApplicationContracts;
using Shijing.Modules.Validation.Application;
using Shijing.UseCases;

namespace Shijing.Host;

public static class NumericChecks
{
    public static INumericChecks Create() => new OrganizationChecks(new NumericPolicy());
}
