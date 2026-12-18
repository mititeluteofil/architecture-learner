using System.Text.Json.Nodes;
using LoanServicing.PaymentsService.Application.Port.Out;
using LoanServicing.PaymentsService.Domain.Model;

namespace LoanServicing.PaymentsService.Adapter.Persistence;

/// <summary>
/// "Sends" by inserting into <c>outbox</c> (ADR-0020), never into Kafka, and only inside the use case's transaction.
/// The data of each message is described by its JSON Schema in <c>contracts/commands</c> or <c>contracts/events</c>;
/// amounts are decimal strings. Commands go to <c>loan.commands.v1</c>, events to <c>payment.events.v1</c>; the
/// Kafka key is always the loan id (ADR-0021).
/// </summary>
public sealed class PaymentOutboxWriter(PaymentsDatabase db) : IPaymentMessages
{
    public const string CommandsTopic = "loan.commands.v1";
    public const string EventsTopic = "payment.events.v1";

    private const string Insert = """
        INSERT INTO outbox (id, aggregate_type, aggregate_id, event_type, payload, headers, occurred_at, topic,
                            message_key)
        VALUES (@id, @aggregateType, @aggregateId, @eventType, CAST(@payload AS jsonb), CAST('{}' AS jsonb),
                clock_timestamp(), @topic, @key)
        """;

    public void ApplyPaymentToLoan(Guid sagaId, Guid commandId, Payment payment)
    {
        ArgumentNullException.ThrowIfNull(payment);
        var data = new JsonObject
        {
            ["commandId"] = commandId.ToString(),
            ["sagaId"] = sagaId.ToString(),
            ["paymentId"] = payment.Id.Value.ToString(),
            ["loanId"] = payment.LoanId.ToString(),
            ["amount"] = MoneyNode(payment.Amount),
            ["receivedOn"] = payment.ReceivedOn.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
        };
        Write("Loan", payment.LoanId, "loan.ApplyPaymentToLoan.v1", data, CommandsTopic, payment.LoanId);
    }

    public void PaymentCompleted(Payment payment, Money applied, Money refunded)
    {
        ArgumentNullException.ThrowIfNull(payment);
        var data = Base(payment);
        data["amount"] = MoneyNode(payment.Amount);
        data["applied"] = MoneyNode(applied);
        data["refunded"] = MoneyNode(refunded);
        WriteEvent(payment, "payment.PaymentCompleted.v1", data);
    }

    public void PaymentRefunded(Payment payment, Money refunded, RejectionReason reason)
    {
        ArgumentNullException.ThrowIfNull(payment);
        var data = Base(payment);
        data["refunded"] = MoneyNode(refunded);
        data["reason"] = reason.ToString();
        WriteEvent(payment, "payment.PaymentRefunded.v1", data);
    }

    public void RefundIssued(Guid refundId, Payment payment, Money amount)
    {
        ArgumentNullException.ThrowIfNull(payment);
        var data = new JsonObject
        {
            ["refundId"] = refundId.ToString(),
            ["paymentId"] = payment.Id.Value.ToString(),
            ["loanId"] = payment.LoanId.ToString(),
            ["amount"] = MoneyNode(amount),
        };
        WriteEvent(payment, "payment.RefundIssued.v1", data);
    }

    private static JsonObject Base(Payment payment) => new()
    {
        ["paymentId"] = payment.Id.Value.ToString(),
        ["loanId"] = payment.LoanId.ToString(),
    };

    private void WriteEvent(Payment payment, string type, JsonObject data) =>
        Write("Payment", payment.Id.Value, type, data, EventsTopic, payment.LoanId);

    private void Write(string aggregateType, Guid aggregateId, string type, JsonObject data, string topic, Guid key)
    {
        db.RequireActive("Writing to the outbox");
        db.Update(
            Insert,
            ("id", Guid.NewGuid()),
            ("aggregateType", aggregateType),
            ("aggregateId", aggregateId),
            ("eventType", type),
            ("payload", data.ToJsonString()),
            ("topic", topic),
            ("key", key.ToString()));
    }

    private static JsonObject MoneyNode(Money money) => new()
    {
        ["amount"] = money.Amount.ToString(System.Globalization.CultureInfo.InvariantCulture),
        ["currency"] = money.Currency.Code,
    };
}
