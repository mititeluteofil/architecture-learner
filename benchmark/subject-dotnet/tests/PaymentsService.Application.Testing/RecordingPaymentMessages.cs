using LoanServicing.PaymentsService.Application.Port.Out;
using LoanServicing.PaymentsService.Domain.Model;

namespace LoanServicing.PaymentsService.Application.Testing;

/// <summary>Records what would go to the outbox: commands as records, events as readable strings.</summary>
public sealed class RecordingPaymentMessages : IPaymentMessages
{
    public sealed record Command(Guid SagaId, Guid CommandId, Payment Payment);

    public List<Command> Commands { get; } = [];

    public List<string> Events { get; } = [];

    public void ApplyPaymentToLoan(Guid sagaId, Guid commandId, Payment payment) =>
        Commands.Add(new Command(sagaId, commandId, payment));

    public void PaymentCompleted(Payment payment, Money applied, Money refunded) =>
        Events.Add($"completed:{applied}:{refunded}");

    public void PaymentRefunded(Payment payment, Money refunded, RejectionReason reason) =>
        Events.Add($"refunded:{refunded}:{reason}");

    public void RefundIssued(Guid refundId, Payment payment, Money amount) => Events.Add($"refundIssued:{amount}");
}
