using System.Diagnostics;
using System.Globalization;
using Confluent.Kafka;
using LoanServicing.Loans.Application.Port.In;
using LoanServicing.Loans.Domain.Error;
using LoanServicing.Loans.Domain.Model;
using Microsoft.Extensions.Logging;

namespace LoanServicing.Loans.Adapter.Messaging;

/// <summary>
/// Consumes <c>ApplyPaymentToLoan</c> commands from payments-service and answers on <c>loan.replies.v1</c>
/// through the outbox. It calls the same <see cref="IApplyPayment"/> port the HTTP endpoint used (ADR-0010).
/// </summary>
/// <remarks>
/// Inbox insert, payment and reply are one transaction (ADR-0024). A domain error rolls that transaction back and
/// a second one records the inbox row and a rejection reply instead; <see cref="ConcurrentModification"/> is
/// rethrown so Kafka retries the message.
/// </remarks>
public sealed class LoanCommandListener(IApplyPayment applyPayment, ICommandInbox inbox, IReplyOutbox replyOutbox,
    ITransactionRunner transaction, TimeProvider clock, ILogger<LoanCommandListener> log)
{
    public void OnCommand(ConsumeResult<string, string> record)
    {
        var envelope = Envelope.Parse(record.Message?.Value);
        if (envelope.Type != ApplyPaymentToLoanMessage.Type)
        {
            log.LogWarning("Ignoring unknown command type {Type} (message {Id})", envelope.Type, envelope.Id);
            return;
        }

        Handle(ApplyPaymentToLoanMessage.From(envelope));
    }

    internal void Handle(ApplyPaymentToLoanMessage command)
    {
        try
        {
            transaction.Execute(() =>
            {
                if (!inbox.FirstDelivery(command.MessageId))
                {
                    log.LogInformation("Command {Id} was already processed, skipping", command.MessageId);
                    return;
                }

                var result = applyPayment.Apply(ToCommand(command));
                Reply(command, LoanReplies.PaymentApplied,
                    LoanReplies.Applied(command, result, DateOnly.FromDateTime(clock.GetLocalNow().DateTime)));
            });
        }
        catch (DomainException e) when (e is not ConcurrentModification)
        {
            var reason = ReasonOf(e);
            log.LogInformation("Command {Id} rejected as {Reason}: {Message}", command.MessageId, reason, e.Message);
            transaction.Execute(() =>
            {
                if (inbox.FirstDelivery(command.MessageId))
                {
                    Reply(command, LoanReplies.PaymentRejected, LoanReplies.Rejected(command, reason));
                }
            });
        }
    }

    /// <summary>A loan id or amount that cannot exist in this loan service is a domain rejection, not a poison message.</summary>
    private static IApplyPayment.Command ToCommand(ApplyPaymentToLoanMessage command)
    {
        LoanId loanId;
        try
        {
            loanId = new LoanId(Guid.Parse(command.LoanId));
        }
        catch (Exception e) when (e is FormatException or ArgumentException)
        {
            throw new LoanNotFound(command.LoanId);
        }

        Money amount;
        try
        {
            amount = new Money(decimal.Parse(command.Amount, NumberStyles.Float, CultureInfo.InvariantCulture),
                Currency.GetInstance(command.Currency));
        }
        catch (Exception e) when (e is FormatException or ArgumentException or OverflowException)
        {
            throw new InvalidAmount("Unusable amount " + command.Amount + " " + command.Currency);
        }

        return new IApplyPayment.Command(loanId, new PaymentId(command.PaymentId), amount);
    }

    private void Reply(ApplyPaymentToLoanMessage command, string type, string dataJson) =>
        replyOutbox.Append(command.ReplyKey(), type, dataJson, LoanReplies.Headers(type));

    internal static LoanReplies.Reason ReasonOf(DomainException e) =>
        // A new DomainException subtype is not mapped until it is added here; the last arm fails loudly.
        e switch
        {
            LoanNotFound => LoanReplies.Reason.NotFound,
            IllegalTransition => LoanReplies.Reason.LoanClosed,
            CurrencyMismatch => LoanReplies.Reason.CurrencyMismatch,
            InvalidAmount => LoanReplies.Reason.CurrencyMismatch,
            ConcurrentModification => throw e,
            _ => throw new UnreachableException(),
        };
}
