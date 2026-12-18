using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using LoanServicing.LoanService.Application.Port.In;
using LoanServicing.LoanService.Domain.Error;
using LoanServicing.LoanService.Domain.Model;
using Microsoft.Extensions.Logging;

namespace LoanServicing.LoanService.Adapter.Messaging;

/// <summary>
/// Handles <c>loan.ApplyPaymentToLoan.v1</c> (ADR-0023, ADR-0024). The inbox row, the payment and the reply
/// are one transaction, so a redelivered command changes nothing and an applied payment always has its reply.
/// <para>
/// The inbox key is the <c>commandId</c>, not the envelope id: the saga sweeper resends a command with the same
/// <c>commandId</c> but a new envelope id, and the payment must still be applied once.
/// </para>
/// <para>
/// A <see cref="DomainException"/> the reply can express becomes <c>PaymentRejectedByLoan</c>, written in a second
/// transaction (the first one is rolled back, so the loan is untouched). Errors it cannot express
/// (<see cref="InvalidAmount"/>) propagate and end on the dead-letter topic.
/// </para>
/// </summary>
public sealed class ApplyPaymentCommandListener(
    IApplyPayment applyPayment,
    IInbox inbox,
    IReplyOutbox replies,
    ITransactionOperations transaction,
    ILogger<ApplyPaymentCommandListener> log)
{
    internal const string Applied = "loan.PaymentAppliedToLoan.v1";
    internal const string Rejected = "loan.PaymentRejectedByLoan.v1";

    public void OnMessage(string envelope)
    {
        var command = Parse(envelope);
        if (command.LoanId is null)
        {
            Reject(command, "NOT_FOUND");
            return;
        }

        try
        {
            transaction.Execute<object?>(() =>
            {
                if (!inbox.FirstDelivery(command.CommandId))
                {
                    log.LogInformation("Command {CommandId} was already handled; skipping", command.CommandId);
                    return null;
                }

                var result = applyPayment.Handle(new IApplyPayment.Command(
                    command.LoanId, new PaymentId(command.PaymentId), command.Amount, command.ReceivedOn));
                replies.Append(command.LoanId.Value, Applied, AppliedData(command, result));
                return null;
            });
        }
        catch (DomainException e)
        {
            var reason = ReasonOf(e);
            log.LogInformation("Command {CommandId} rejected: {Message}", command.CommandId, e.Message);
            Reject(command, reason);
        }
    }

    private void Reject(Command command, string reason) =>
        transaction.Execute<object?>(() =>
        {
            if (inbox.FirstDelivery(command.CommandId))
            {
                replies.Append(command.LoanUuid, Rejected, RejectedData(command, reason));
            }

            return null;
        });

    private static string ReasonOf(DomainException e) => e switch
    {
        LoanNotFound => "NOT_FOUND",
        CurrencyMismatch => "CURRENCY_MISMATCH",
        // A draft, paid-in-full or closed loan does not accept payments.
        IllegalTransition => "LOAN_CLOSED",
        // The reply has no value for it; retrying cannot help, so it goes to the dead-letter topic.
        InvalidAmount => throw new MalformedMessageException(
            "Payment cannot be expressed as a rejection: " + e.Message, e),
        _ => throw new MalformedMessageException("Unexpected domain error: " + e.Message, e),
    };

    private sealed record Command(
        Guid CommandId, Guid SagaId, Guid PaymentId, Guid LoanUuid, LoanId? LoanId, Money Amount, DateOnly ReceivedOn);

    private static Command Parse(string envelope)
    {
        JsonNode? root;
        try
        {
            root = JsonNode.Parse(envelope);
        }
        catch (JsonException e)
        {
            throw new MalformedMessageException("Command is not valid JSON", e);
        }

        if (root is not JsonObject rootObject || rootObject["data"] is not JsonObject data)
        {
            throw new MalformedMessageException("Command has no data object");
        }

        try
        {
            var loanUuid = Uuid(data, "loanId");
            var amount = Required(data, "amount");
            var money = new Money(
                decimal.Parse(Text(amount, "amount"), NumberStyles.Float, CultureInfo.InvariantCulture),
                Currency.Of(Text(amount, "currency")));
            return new Command(
                Uuid(data, "commandId"), Uuid(data, "sagaId"), Uuid(data, "paymentId"), loanUuid,
                LoanIdOrNull(loanUuid), money,
                DateOnly.ParseExact(Text(data, "receivedOn"), "yyyy-MM-dd", CultureInfo.InvariantCulture));
        }
        catch (InvalidAmount e)
        {
            throw new MalformedMessageException("Command amount is invalid: " + e.Message, e);
        }
        catch (Exception e) when (e is ArgumentException or FormatException or OverflowException)
        {
            throw new MalformedMessageException("Command is malformed: " + e.Message, e);
        }
    }

    /// <summary>A loan id that is not a v7 UUID cannot name a loan: the loan is "not found".</summary>
    private static LoanId? LoanIdOrNull(Guid id)
    {
        try
        {
            return new LoanId(id);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    private static JsonNode Required(JsonNode node, string field) =>
        node[field] ?? throw new MalformedMessageException($"Command has no {field}");

    private static string Text(JsonNode node, string field)
    {
        var value = Required(node, field);
        if (value is JsonValue v && v.TryGetValue<string>(out var text))
        {
            return text;
        }

        throw new MalformedMessageException($"Command field {field} is not a string");
    }

    private static Guid Uuid(JsonNode node, string field) => Guid.Parse(Text(node, field));

    private static string AppliedData(Command command, PaymentApplication result)
    {
        var data = Base(command);
        data["applied"] = MoneyNode(result.Applied);
        data["excess"] = MoneyNode(result.Excess);
        return data.ToJsonString();
    }

    private static string RejectedData(Command command, string reason)
    {
        var data = Base(command);
        data["reason"] = reason;
        return data.ToJsonString();
    }

    private static JsonObject Base(Command command) => new()
    {
        ["commandId"] = command.CommandId.ToString(),
        ["sagaId"] = command.SagaId.ToString(),
        ["paymentId"] = command.PaymentId.ToString(),
        ["loanId"] = command.LoanUuid.ToString(),
    };

    private static JsonObject MoneyNode(Money money) => new()
    {
        ["amount"] = money.Amount.ToString(CultureInfo.InvariantCulture),
        ["currency"] = money.Currency.Code,
    };
}
