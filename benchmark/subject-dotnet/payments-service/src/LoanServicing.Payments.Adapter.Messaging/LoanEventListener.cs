using System.Collections.Frozen;
using System.Text.Json.Nodes;
using Confluent.Kafka;
using LoanServicing.Payments.Application.Port.In;
using LoanServicing.Payments.Domain.Model;
using Microsoft.Extensions.Logging;

namespace LoanServicing.Payments.Adapter.Messaging;

/// <summary>
/// Consumes <c>loan.events.v1</c> only to fill the local loan view with currency and state (ADR-0022). Nothing here
/// ever starts a saga or sends a command.
/// </summary>
public sealed class LoanEventListener(IRecordLoanEvent handler, IPaymentsInbox inbox, ITransactionRunner transaction,
    TimeProvider clock, ILogger<LoanEventListener> log)
{
    /// <summary>Event type to the loan state it leads to; events that do not change the state are not listed.</summary>
    internal static readonly FrozenDictionary<string, string> StateAfter = new Dictionary<string, string>
    {
        ["loan.LoanOriginated.v1"] = "DRAFT",
        ["loan.LoanActivated.v1"] = "ACTIVE",
        ["loan.LoanDelinquent.v1"] = "DELINQUENT",
        ["loan.LoanCured.v1"] = "ACTIVE",
        ["loan.LoanPaidInFull.v1"] = "PAID_IN_FULL",
        ["loan.LoanClosed.v1"] = "CLOSED",
    }.ToFrozenDictionary();

    public void OnEvent(ConsumeResult<string, string> record)
    {
        ArgumentNullException.ThrowIfNull(record);
        var envelope = Envelope.Parse(record.Message?.Value, clock);
        if (!StateAfter.TryGetValue(envelope.Type, out var state))
        {
            return;
        }

        string? currency = null;
        if (envelope.Data is JsonObject data && data["principal"] is JsonObject principal
            && principal["currency"] is { } code)
        {
            currency = code.ToString();
        }

        var notice = new IRecordLoanEvent.Notice(new LoanId(envelope.Uuid("loanId")), currency, state, envelope.Time);
        transaction.Execute(() =>
        {
            if (inbox.FirstDelivery(envelope.Id))
            {
                handler.Record(notice);
            }
            else
            {
                log.LogDebug("Loan event {Id} was already processed, skipping", envelope.Id);
            }
        });
    }
}
