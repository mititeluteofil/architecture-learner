using System.Text.Json.Nodes;
using LoanServicing.PaymentsService.Application.Port.In;
using LoanServicing.PaymentsService.Domain.Model;

namespace LoanServicing.PaymentsService.Adapter.Messaging;

/// <summary>
/// Consumes <c>loan.events.v1</c> only to keep <c>loan_view</c> up to date (ADR-0022): the loan's state after each
/// lifecycle event, and its currency from <c>LoanOriginated</c>. Other events, such as <c>PaymentApplied</c>, do not
/// change the view and are skipped.
/// </summary>
public sealed class LoanEventsListener(ITrackLoan trackLoan)
{
    /// <summary>Event type to the loan state it leads to.</summary>
    internal static readonly IReadOnlyDictionary<string, string> StateAfter = new Dictionary<string, string>
    {
        ["loan.LoanOriginated.v1"] = "DRAFT",
        ["loan.LoanActivated.v1"] = "ACTIVE",
        ["loan.LoanDelinquent.v1"] = "DELINQUENT",
        ["loan.LoanCured.v1"] = "ACTIVE",
        ["loan.LoanPaidInFull.v1"] = "PAID_IN_FULL",
        ["loan.LoanClosed.v1"] = "CLOSED",
    };

    public void OnMessage(string envelope)
    {
        var root = MessageJson.ReadObject(envelope);
        var type = MessageJson.TextOrNull(root, "type");
        var id = MessageJson.TextOrNull(root, "id");
        if (type is null || id is null)
        {
            throw new MalformedMessageException("Message has no type or id");
        }

        if (!StateAfter.TryGetValue(type, out var state))
        {
            return;
        }

        var data = root["data"];
        try
        {
            var loanId = MessageJson.ParseUuid(MessageJson.TextOrNull(data, "loanId") ?? "");
            var currencyCode = MessageJson.TextOrNull((data as JsonObject)?["principal"], "currency");
            var currency = currencyCode is null ? null : Currency.Of(currencyCode);
            trackLoan.Handle(MessageJson.ParseUuid(id), new ITrackLoan.LoanChange(loanId, state, currency));
        }
        catch (ArgumentException e)
        {
            throw new MalformedMessageException($"Loan event is malformed: {e.Message}", e);
        }
    }
}
