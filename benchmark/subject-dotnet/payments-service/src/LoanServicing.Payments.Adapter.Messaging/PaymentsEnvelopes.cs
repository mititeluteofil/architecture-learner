using System.Diagnostics;
using System.Globalization;
using System.Text.Json.Nodes;
using LoanServicing.Payments.Application.Port.Out;
using LoanServicing.Payments.Domain.Event;
using LoanServicing.Payments.Domain.Model;

namespace LoanServicing.Payments.Adapter.Messaging;

/// <summary>
/// CloudEvents-attribute JSON envelopes <c>{ id, type, source, subject, time, dataschema, data }</c> for what
/// payments-service sends (ADR-0021). The outbox stores the whole envelope, because the command's envelope id is the
/// command id and must stay the same when the command is resent.
/// </summary>
public sealed class PaymentsEnvelopes
{
    public const string Source = "/payments-service";
    public const string ApplyPaymentToLoanType = "payment.ApplyPaymentToLoan.v1";

    /// <summary>A finished envelope and where it goes.</summary>
    public sealed record Outgoing(string Topic, string Key, string Type, string EnvelopeJson, string HeadersJson);

    /// <summary>The command to loan-service, keyed by loan id; its envelope id is the command id.</summary>
    public Outgoing ApplyPaymentToLoan(ISagaMessages.ApplyPaymentToLoan command, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(command);
        var data = new JsonObject
        {
            ["sagaId"] = command.SagaId.ToString(),
            ["commandId"] = command.CommandId.ToString(),
            ["paymentId"] = command.PaymentId.ToString(),
            ["loanId"] = command.LoanId.ToString(),
            ["amount"] = MoneyNode(command.Amount),
            ["receivedOn"] = Iso(command.ReceivedOn),
        };
        return BuildOutgoing(KafkaTopics.LoanCommands, command.LoanId.ToString(), ApplyPaymentToLoanType,
            command.CommandId.Value, command.LoanId.Value, now, "contracts/messages/ApplyPaymentToLoan.v1.json", data);
    }

    /// <summary><c>payment.PaymentCompleted.v1</c> on <c>payment.events.v1</c>, keyed by loan id.</summary>
    public Outgoing Event(PaymentEvent paymentEvent, Guid messageId, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(paymentEvent);
        var type = EventType(paymentEvent);
        var data = new JsonObject
        {
            ["paymentId"] = paymentEvent.PaymentId.ToString(),
            ["loanId"] = paymentEvent.LoanId.ToString(),
        };
        switch (paymentEvent)
        {
            case PaymentCompleted e:
                data["amount"] = MoneyNode(e.Amount);
                data["applied"] = MoneyNode(e.Applied);
                data["refunded"] = MoneyNode(e.Refunded);
                break;
            case PaymentRefunded e:
                data["refunded"] = MoneyNode(e.Refunded);
                data["reason"] = e.Reason.ToString();
                break;
            case RefundIssued e:
                data["refundId"] = e.RefundId.ToString();
                data["amount"] = MoneyNode(e.Amount);
                data["cause"] = e.Cause.ToString();
                break;
            case PaymentFailed e:
                data["reason"] = e.Reason;
                break;
            default:
                throw new UnreachableException();
        }

        data["on"] = Iso(paymentEvent.On);
        var name = paymentEvent.GetType().Name;
        return BuildOutgoing(KafkaTopics.PaymentEvents, paymentEvent.LoanId.ToString(), type, messageId,
            paymentEvent.LoanId.Value, now, $"contracts/events/payment/{name}.v1.json", data);
    }

    public static string EventType(PaymentEvent paymentEvent)
    {
        ArgumentNullException.ThrowIfNull(paymentEvent);
        return "payment." + paymentEvent.GetType().Name + ".v1";
    }

    private static Outgoing BuildOutgoing(string topic, string key, string type, Guid id, Guid subject,
        DateTimeOffset time, string dataSchema, JsonObject data)
    {
        var envelope = new JsonObject
        {
            ["id"] = id.ToString(),
            ["type"] = type,
            ["source"] = Source,
            ["subject"] = subject.ToString(),
            ["time"] = InstantString(time),
            ["dataschema"] = dataSchema,
            ["data"] = data,
        };
        var headers = new JsonObject { ["ce_type"] = type };
        return new Outgoing(topic, key, type, envelope.ToJsonString(), headers.ToJsonString());
    }

    /// <summary>Like Java's <c>Instant.toString()</c>: UTC, and the fraction shows 3, 6 or 9 digits, or none.</summary>
    internal static string InstantString(DateTimeOffset time)
    {
        var utc = time.UtcDateTime;
        var nanos = utc.Ticks % TimeSpan.TicksPerSecond * 100;
        var text = utc.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture);
        if (nanos == 0)
        {
            return text + "Z";
        }

        var fraction = nanos % 1_000_000 == 0 ? (nanos / 1_000_000).ToString("D3", CultureInfo.InvariantCulture)
            : nanos % 1_000 == 0 ? (nanos / 1_000).ToString("D6", CultureInfo.InvariantCulture)
            : nanos.ToString("D9", CultureInfo.InvariantCulture);
        return text + "." + fraction + "Z";
    }

    private static JsonObject MoneyNode(Money money) => new()
    {
        ["amount"] = money.Amount.ToString(CultureInfo.InvariantCulture),
        ["currency"] = money.Currency.Code,
    };

    private static string Iso(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
