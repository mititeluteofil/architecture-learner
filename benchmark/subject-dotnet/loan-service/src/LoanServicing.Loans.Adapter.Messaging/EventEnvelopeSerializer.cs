using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using LoanServicing.Loans.Domain.Event;
using LoanServicing.Loans.Domain.Model;

namespace LoanServicing.Loans.Adapter.Messaging;

/// <summary>
/// CloudEvents-attribute JSON envelope <c>{ id, type, source, subject, time, dataschema, data }</c> (ADR-0021).
/// The outbox stores <c>data</c> and the type; the envelope is assembled when the row is relayed.
/// </summary>
public sealed class EventEnvelopeSerializer
{
    public const string Source = "/loan-service";

    /// <summary><c>loan.PaymentApplied.v1</c>; a breaking change would add a <c>.v2</c> type.</summary>
    public string EventType(LoanEvent loanEvent) => "loan." + loanEvent.GetType().Name + ".v1";

    /// <summary>JSON text of the envelope's <c>data</c> member.</summary>
    public string Data(LoanEvent loanEvent)
    {
        var data = new JsonObject { ["loanId"] = loanEvent.LoanId.ToString() };
        switch (loanEvent)
        {
            case LoanOriginated e:
                data["borrowerId"] = e.Borrower.Value.ToString();
                data["principal"] = MoneyNode(e.Principal);
                data["annualInterestRatePercent"] = PlainString(e.Rate.AnnualPercent);
                data["termMonths"] = e.Term.Months;
                data["firstDueDate"] = Iso(e.FirstDue);
                break;
            case LoanActivated e:
                data["on"] = Iso(e.On);
                break;
            case PaymentApplied e:
                data["paymentId"] = e.PaymentId.Value.ToString();
                data["applied"] = MoneyNode(e.Applied);
                data["excess"] = MoneyNode(e.Excess);
                data["on"] = Iso(e.On);
                break;
            case LoanDelinquent e:
                data["on"] = Iso(e.On);
                data["daysPastDue"] = e.DaysPastDue;
                break;
            case LoanCured e:
                data["on"] = Iso(e.On);
                break;
            case LoanPaidInFull e:
                data["on"] = Iso(e.On);
                break;
            case LoanClosed e:
                data["on"] = Iso(e.On);
                break;
            default:
                throw new UnreachableException();
        }

        return data.ToJsonString();
    }

    /// <summary>JSON text of the outbox <c>headers</c> column, copied onto the Kafka record.</summary>
    public string Headers(LoanEvent loanEvent) =>
        new JsonObject { ["ce_type"] = EventType(loanEvent) }.ToJsonString();

    /// <summary>Builds the envelope for one outbox row; <paramref name="dataJson"/> is embedded as the <c>data</c> member.</summary>
    public string Envelope(Guid id, string type, Guid subject, DateTimeOffset time, string dataJson)
    {
        var data = JsonNode.Parse(dataJson) ?? throw new InvalidOperationException("Outbox payload is not JSON");
        var envelope = new JsonObject
        {
            ["id"] = id.ToString(),
            ["type"] = type,
            ["source"] = Source,
            ["subject"] = subject.ToString(),
            ["time"] = InstantString(time),
            ["dataschema"] = DataSchema(type),
            ["data"] = data,
        };
        return envelope.ToJsonString();
    }

    /// <summary>
    /// <c>loan.PaymentApplied.v1</c> to <c>contracts/events/loan/PaymentApplied.v1.json</c>. Replies are not events,
    /// so theirs sit in <c>contracts/messages/</c>.
    /// </summary>
    internal static string DataSchema(string type)
    {
        var parts = type.Split('.');
        if (LoanReplies.IsReply(type))
        {
            return "contracts/messages/" + parts[1] + "." + parts[2] + ".json";
        }

        return "contracts/events/" + parts[0] + "/" + parts[1] + "." + parts[2] + ".json";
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
        ["amount"] = PlainString(money.Amount),
        ["currency"] = money.Currency.Code,
    };

    private static string PlainString(decimal value) => value.ToString(CultureInfo.InvariantCulture);

    private static string Iso(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
