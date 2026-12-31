using CommunityToolkit.Mvvm.ComponentModel;
using SceneTrove.Contracts;

namespace SceneTrove.Presentation;

public sealed partial class Connection(ISession client) : ObservableObject
{
    [ObservableProperty] public partial Session? Current { get; private set; }
    public async Task<Session> OpenAsync(CancellationToken cancellation)
    {
        Current = null;
        var session = await client.ConnectAsync(cancellation);
        if (session.Major != 1) throw new InvalidDataException(TextOf("核心版本不兼容"));
        return Current = session;
    }
}
