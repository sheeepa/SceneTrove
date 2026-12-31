using SceneTrove.Modules.Preview.Contracts;
using SceneTrove.Modules.Preview.Domain;
namespace SceneTrove.Modules.Preview.Application;

public sealed class PicturePolicy : IPreviewPolicy
{
    public string? Check(byte[] bytes, bool remote) => PreviewBudget.Validate(bytes, remote);
}
