using System.Globalization;
using System.Text.Json.Nodes;
using LoanServicing.LoanApplication.Port.In;
using LoanServicing.LoanDomain.Model;
using Microsoft.Extensions.Logging;

namespace LoanServicing.LoanAdapterMessaging;

/// <summary>
/// Consumes <c>loan.commands.v1</c> (ADR-0024). Parsing is all it does: the inbox, the transaction and the reply
/// belong to <see cref="IHandleApplyPaymentCommand"/>. A message that cannot be parsed is a <see cref="MalformedCommand"/>
/// and is dead-lettered at once; any other failure of the handler is retried with backoff, then dead-lettered.
/// </summary>
public sealed class LoanCommandsListener
{
    internal const string ApplyPayment = "payments.ApplyPaymentToLoan.v1";

    private readonly IHandleApplyPaymentCommand _handler;
    private readonly ILogger<LoanCommandsListener> _log;

    public LoanCommandsListener(IHandleApplyPaymentCommand handler, ILogger<LoanCommandsListener> log)
    {
        _handler = handler;
        _log = log;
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
            throw new MalformedCommand("Not a command envelope", e);
        }

        if (type != ApplyPayment)
        {
            _log.LogWarning("Ignoring a message of unknown type {Type} on {Topic}", type, KafkaTopics.LoanCommands);
            return;
        }

        _handler.Handle(Parse(envelope));
    }

    private static IHandleApplyPaymentCommand.Command Parse(JsonNode envelope)
    {
        try
        {
            JsonNode data = envelope["data"]!;
            JsonNode amount = data["amount"]!;
            return new IHandleApplyPaymentCommand.Command(
                Guid.Parse(data["commandId"]!.GetValue<string>()),
                Guid.Parse(data["sagaId"]!.GetValue<string>()),
                new PaymentId(Guid.Parse(data["paymentId"]!.GetValue<string>())),
                new LoanId(Guid.Parse(data["loanId"]!.GetValue<string>())),
                new Money(
                    decimal.Parse(amount["amount"]!.GetValue<string>(), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture),
                    Currency.GetInstance(amount["currency"]!.GetValue<string>())));
        }
        catch (Exception e)
        {
            throw new MalformedCommand("Unreadable " + ApplyPayment + " command", e);
        }
    }
}
