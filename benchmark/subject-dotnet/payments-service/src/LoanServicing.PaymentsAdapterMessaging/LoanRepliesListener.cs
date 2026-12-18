using System.Globalization;
using System.Text.Json.Nodes;
using LoanServicing.PaymentsApplication.Port.In;
using LoanServicing.PaymentsDomain.Model;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace LoanServicing.PaymentsAdapterMessaging;

/// <summary>
/// Consumes <c>loan.replies.v1</c> (ADR-0024). It only parses: the inbox, the transaction and the saga belong to
/// <see cref="IHandleLoanReply"/>. The inbox key is the envelope id, which is the same on every redelivery of one message.
/// </summary>
public sealed class LoanRepliesListener
{
    internal const string Applied = "loan.PaymentAppliedToLoan.v1";
    internal const string Rejected = "loan.PaymentRejectedByLoan.v1";

    private readonly IHandleLoanReply _handler;
    private readonly ILogger _log;

    public LoanRepliesListener(IHandleLoanReply handler, ILogger<LoanRepliesListener>? log = null)
    {
        _handler = handler;
        _log = log ?? NullLogger<LoanRepliesListener>.Instance;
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

        if (type != Applied && type != Rejected)
        {
            _log.LogWarning("Ignoring a message of unknown type {Type} on {Topic}", type, KafkaTopics.LoanReplies);
            return;
        }

        _handler.Handle(Parse(type, envelope));
    }

    internal static IHandleLoanReply.Reply Parse(string type, JsonNode envelope)
    {
        try
        {
            JsonNode data = envelope["data"]!;
            Guid messageId = Guid.Parse(envelope["id"]!.GetValue<string>());
            Guid sagaId = Guid.Parse(data["sagaId"]!.GetValue<string>());
            Guid commandId = Guid.Parse(data["commandId"]!.GetValue<string>());
            if (type == Applied)
            {
                return new IHandleLoanReply.Applied(messageId, sagaId, commandId, MoneyOf(data["applied"]!), MoneyOf(data["excess"]!));
            }

            string reason = data["reason"]!.GetValue<string>();
            if (!Enum.TryParse(reason, false, out RejectionReason parsed) || !Enum.IsDefined(parsed) || parsed.ToString() != reason)
            {
                throw new ArgumentException("No rejection reason " + reason);
            }

            return new IHandleLoanReply.Rejected(messageId, sagaId, commandId, parsed);
        }
        catch (Exception e)
        {
            throw new MalformedMessage("Unreadable " + type + " reply", e);
        }
    }

    private static Money MoneyOf(JsonNode node) =>
        new(decimal.Parse(node["amount"]!.GetValue<string>(), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture),
            Currency.GetInstance(node["currency"]!.GetValue<string>()));
}
