using System.Text.Json.Nodes;
using LoanServicing.PaymentsApplication.Port.In;
using LoanServicing.PaymentsDomain.Model;

namespace LoanServicing.PaymentsAdapterMessaging;

/// <summary>
/// Consumes <c>loan.events.v1</c> only to cache the loan's currency and state in <c>loan_view</c> (ADR-0022).
/// Events that change neither are skipped.
/// </summary>
public sealed class LoanEventsListener
{
    /// <summary>The state each lifecycle event leaves the loan in.</summary>
    internal static readonly IReadOnlyDictionary<string, string> StateAfter = new Dictionary<string, string>
    {
        ["loan.LoanOriginated.v1"] = "DRAFT",
        ["loan.LoanActivated.v1"] = "ACTIVE",
        ["loan.LoanDelinquent.v1"] = "DELINQUENT",
        ["loan.LoanCured.v1"] = "ACTIVE",
        ["loan.LoanPaidInFull.v1"] = "PAID_IN_FULL",
        ["loan.LoanClosed.v1"] = "CLOSED",
    };

    private readonly IHandleLoanEvent _handler;

    public LoanEventsListener(IHandleLoanEvent handler)
    {
        _handler = handler;
    }

    public void OnMessage(string value)
    {
        JsonNode envelope;
        string type;
        try
        {
            envelope = JsonNode.Parse(value)!;
            type = envelope["type"]!.GetValue<string>();
        }
        catch (Exception e)
        {
            throw new MalformedMessage("Not an envelope", e);
        }

        if (!StateAfter.TryGetValue(type, out string? state))
        {
            return;
        }

        IHandleLoanEvent.Command command;
        try
        {
            JsonNode data = envelope["data"]!;
            Currency? currency = type == "loan.LoanOriginated.v1"
                ? Currency.GetInstance(data["principal"]!["currency"]!.GetValue<string>())
                : null;
            command = new IHandleLoanEvent.Command(
                Guid.Parse(envelope["id"]!.GetValue<string>()),
                new LoanId(Guid.Parse(data["loanId"]!.GetValue<string>())),
                state,
                currency);
        }
        catch (Exception e)
        {
            throw new MalformedMessage("Unreadable " + type + " event", e);
        }

        _handler.Handle(command);
    }
}
