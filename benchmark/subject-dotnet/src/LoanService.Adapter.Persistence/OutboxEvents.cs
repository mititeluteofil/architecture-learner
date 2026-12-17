using System.Diagnostics;
using System.Globalization;
using System.Text.Json.Nodes;
using LoanServicing.LoanService.Domain.Event;
using LoanServicing.LoanService.Domain.Model;

namespace LoanServicing.LoanService.Adapter.Persistence;

/// <summary>
/// Maps each domain event to its envelope type and its <c>data</c> JSON, as described by
/// <c>contracts/events/loan/&lt;Event&gt;.v1.json</c> (ADR-0021). Amounts are decimal strings. C# cannot check the
/// switch for exhaustiveness, so a test enumerates the <see cref="LoanEvent"/> subclasses.
/// </summary>
internal static class OutboxEvents
{
    internal const string AggregateType = "Loan";

    /// <summary>An event ready to be stored: the <c>loan.&lt;Name&gt;.v1</c> type and the <c>data</c> object.</summary>
    internal sealed record Mapped(string Type, JsonObject Data);

    internal static Mapped Map(LoanEvent loanEvent)
    {
        switch (loanEvent)
        {
            case LoanOriginated e:
            {
                var data = Base(e);
                data["borrowerId"] = e.Borrower.Value.ToString();
                data["principal"] = MoneyNode(e.Principal);
                data["annualRatePercent"] = Plain(e.Rate.AnnualPercent);
                data["termMonths"] = e.Term.Months;
                return new Mapped("loan.LoanOriginated.v1", data);
            }

            case LoanActivated e:
                return new Mapped("loan.LoanActivated.v1", On(Base(e), e.On));
            case PaymentApplied e:
            {
                var data = Base(e);
                data["paymentId"] = e.PaymentId.Value.ToString();
                data["applied"] = MoneyNode(e.Applied);
                data["excess"] = MoneyNode(e.Excess);
                return new Mapped("loan.PaymentApplied.v1", On(data, e.On));
            }

            case LoanDelinquent e:
            {
                var data = Base(e);
                data["daysPastDue"] = e.DaysPastDue;
                return new Mapped("loan.LoanDelinquent.v1", On(data, e.On));
            }

            case LoanCured e:
                return new Mapped("loan.LoanCured.v1", On(Base(e), e.On));
            case LoanPaidInFull e:
                return new Mapped("loan.LoanPaidInFull.v1", On(Base(e), e.On));
            case LoanClosed e:
                return new Mapped("loan.LoanClosed.v1", On(Base(e), e.On));
            default:
                throw new UnreachableException($"Event {loanEvent?.GetType().Name ?? "null"} has no outbox mapping");
        }
    }

    private static JsonObject Base(LoanEvent e) => new() { ["loanId"] = e.LoanId.Value.ToString() };

    private static JsonObject On(JsonObject data, DateOnly on)
    {
        data["on"] = on.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        return data;
    }

    private static JsonObject MoneyNode(Money money) => new()
    {
        ["amount"] = money.Amount.ToString(CultureInfo.InvariantCulture),
        ["currency"] = money.Currency.Code,
    };

    /// <summary>Java's <c>stripTrailingZeros().toPlainString()</c>.</summary>
    private static string Plain(decimal value) => (value / 1.0000000000000000000000000000m).ToString(CultureInfo.InvariantCulture);
}
