namespace Shijing.Contracts;
public sealed record DeliveryReply(string Operation,string Step,string? Ticket,string? Action,
    string Target,string Bytes,string[] Names,int Added,int Reused,string Proof);
public interface IDelivery : ISession
{
    Task<DeliveryReply> StatusAsync(CancellationToken ct);
    Task<DeliveryReply> PrepareAsync(string action,CancellationToken ct);
    Task<DeliveryReply> CancelAsync(string ticket,CancellationToken ct);
    Task<DeliveryReply> ConfirmAsync(string operation,string action,string ticket,CancellationToken ct);
}
