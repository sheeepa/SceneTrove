using Shijing.Modules.Preview.Contracts;
using Shijing.Modules.Preview.Domain;
namespace Shijing.Modules.Preview.Application;

public sealed class PicturePolicy : IPreviewPolicy
{
    public string? Check(byte[] bytes, bool remote) => PreviewBudget.Validate(bytes, remote);
}
