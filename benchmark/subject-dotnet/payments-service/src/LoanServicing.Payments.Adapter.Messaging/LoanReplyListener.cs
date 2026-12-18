using System.Globalization;
using Confluent.Kafka;
using LoanServicing.Payments.Application.Port.In;
using LoanServicing.Payments.Domain.Model;
using Microsoft.Extensions.Logging;

namespace LoanServicing.Payments.Adapter.Messaging;

/// <summary>
/// Consumes loan-service's replies on <c>loan.replies.v1</c> and feeds them to the saga. Inbox insert and saga step
/// are one transaction (ADR-0024), so a duplicate is a no-op and a failure leaves nothing behind.
/// </summary>
public sealed class LoanReplyListener(IHandleLoanReply handler, IPaymentsInbox inbox, ITransactionRunner transaction,
    TimeProvider clock, ILogger<LoanReplyListener> log)
{
    public const string PaymentApplied = "loan.PaymentAppliedToLoan.v1";
    public const string PaymentRejected = "loan.PaymentRejectedByLoan.v1";

    public void OnReply(ConsumeResult<string, string> record)
    {
        ArgumentNullException.ThrowIfNull(record);
        var envelope = Envelope.Parse(record.Message?.Value, clock);
        var reply = envelope.Type switch
        {
            PaymentApplied => Applied(envelope),
            PaymentRejected => Rejected(envelope),
            _ => null,
        };
        if (reply is null)
        {
            log.LogWarning("Ignoring unknown reply type {Type} (message {Id})", envelope.Type, envelope.Id);
            return;
        }

        transaction.Execute(() =>
        {
            if (inbox.FirstDelivery(envelope.Id))
            {
                handler.Handle(reply);
            }
            else
            {
                log.LogInformation("Reply {Id} was already processed, skipping", envelope.Id);
            }
        });
    }

    private static IHandleLoanReply.Reply Applied(Envelope envelope) =>
        new IHandleLoanReply.Applied(new SagaId(envelope.Uuid("sagaId")), new CommandId(envelope.Uuid("commandId")),
            MoneyOf(envelope, "applied"), MoneyOf(envelope, "excess"));

    private static IHandleLoanReply.Reply Rejected(Envelope envelope)
    {
        var sagaId = new SagaId(envelope.Uuid("sagaId"));
        var commandId = new CommandId(envelope.Uuid("commandId"));
        var text = envelope.Text("reason");
        // Enum.TryParse would also accept numbers, so the name has to be one of the defined ones.
        if (!Enum.GetNames<RejectionReason>().Contains(text, StringComparer.Ordinal))
        {
            throw new MalformedMessageException("Unknown rejection reason in " + envelope.Type);
        }

        return new IHandleLoanReply.Rejected(sagaId, commandId, Enum.Parse<RejectionReason>(text));
    }

    private static Money MoneyOf(Envelope envelope, string field)
    {
        try
        {
            var node = envelope.Node(field);
            return new Money(
                decimal.Parse(node["amount"]!.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture),
                Currency.GetInstance(node["currency"]!.ToString()));
        }
        catch (MalformedMessageException)
        {
            throw;
        }
        catch (Exception e)
        {
            throw new MalformedMessageException($"Bad {field} in {envelope.Type}: {e.Message}", e);
        }
    }
}
