using Shijing.Contracts;
namespace Shijing.Client;

// No path or file list is accepted from a window. Only mounted in an isolated review host.
public sealed partial class CoreClient : IDelivery
{
    public Task<DeliveryReply> StatusAsync(CancellationToken ct) =>
        Send<DeliveryReply>("delivery",ct,_=>new {kind="status"});
    public Task<DeliveryReply> PrepareAsync(string action,CancellationToken ct) =>
        Send<DeliveryReply>("delivery",ct,_=>new {kind="prepare",action});
    Task<DeliveryReply> IDelivery.CancelAsync(string ticket,CancellationToken ct) =>
        Send<DeliveryReply>("delivery",ct,_=>new {kind="cancel",ticket});
    public Task<DeliveryReply> ConfirmAsync(string operation,string action,string ticket,CancellationToken ct) =>
        Send<DeliveryReply>("delivery",ct,_=>new {kind="confirm",action,ticket,confirmed=true},operation);
}
