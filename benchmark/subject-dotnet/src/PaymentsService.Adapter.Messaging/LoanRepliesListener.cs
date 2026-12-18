using System.Globalization;
using System.Text.Json.Nodes;
using LoanServicing.PaymentsService.Application.Port.In;
using LoanServicing.PaymentsService.Domain.Error;
using LoanServicing.PaymentsService.Domain.Model;
using Microsoft.Extensions.Logging;

namespace LoanServicing.PaymentsService.Adapter.Messaging;

/// <summary>
/// Consumes <c>loan.replies.v1</c> (ADR-0023, ADR-0024). The use case behind <see cref="IHandleLoanReply"/> writes the
/// inbox row (keyed by the envelope id) and the saga change in one transaction. A message that cannot be read goes
/// to the dead-letter topic after no retries; a lost race with another writer is retried.
/// </summary>
public sealed class LoanRepliesListener(IHandleLoanReply handleLoanReply, ILogger<LoanRepliesListener> log)
{
    internal const string Applied = "loan.PaymentAppliedToLoan.v1";
    internal const string Rejected = "loan.PaymentRejectedByLoan.v1";

    public void OnMessage(string envelope)
    {
        var root = MessageJson.ReadObject(envelope);
        var type = MessageJson.Text(root, "type");
        var messageId = MessageJson.Uuid(root, "id");
        if (root["data"] is not JsonObject data)
        {
            throw new MalformedMessageException("Reply has no data object");
        }

        try
        {
            switch (type)
            {
                case Applied:
                    handleLoanReply.Handle(messageId, new IHandleLoanReply.Reply.Applied(
                        MessageJson.Uuid(data, "commandId"), MessageJson.Uuid(data, "sagaId"),
                        MessageJson.Uuid(data, "paymentId"), ToMoney(data, "applied"), ToMoney(data, "excess")));
                    break;
                case Rejected:
                    handleLoanReply.Handle(messageId, new IHandleLoanReply.Reply.Rejected(
                        MessageJson.Uuid(data, "commandId"), MessageJson.Uuid(data, "sagaId"),
                        MessageJson.Uuid(data, "paymentId"), ToReason(MessageJson.Text(data, "reason"))));
                    break;
                default:
                    log.LogWarning("Ignoring reply {MessageId} of unknown type {Type}", messageId, type);
                    break;
            }
        }
        catch (InvalidPayment e)
        {
            throw new MalformedMessageException($"Reply amount is invalid: {e.Message}", e);
        }
        catch (ArgumentException e)
        {
            throw new MalformedMessageException($"Reply is malformed: {e.Message}", e);
        }
    }

    private static RejectionReason ToReason(string text) =>
        Enum.GetNames<RejectionReason>().Contains(text)
            ? Enum.Parse<RejectionReason>(text)
            : throw new ArgumentException($"No enum constant {text}");

    private static Money ToMoney(JsonObject node, string field)
    {
        if (node[field] is not JsonObject money)
        {
            throw new MalformedMessageException($"Field {field} is missing or not an object");
        }

        var amount = MessageJson.Text(money, "amount");
        if (!decimal.TryParse(amount, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value))
        {
            throw new ArgumentException($"Not a number: {amount}");
        }

        return new Money(value, Currency.Of(MessageJson.Text(money, "currency")));
    }
}
