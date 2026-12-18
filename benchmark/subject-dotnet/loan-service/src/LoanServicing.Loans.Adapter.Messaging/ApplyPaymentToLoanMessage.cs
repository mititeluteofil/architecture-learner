using System.Globalization;
using System.Text.Json.Nodes;

namespace LoanServicing.Loans.Adapter.Messaging;

/// <summary>
/// The <c>ApplyPaymentToLoan</c> command as payments-service sends it on <c>loan.commands.v1</c>. The loan id and
/// amount stay text here: a value loan-service cannot use is a rejection reply, not a malformed message.
/// </summary>
public sealed record ApplyPaymentToLoanMessage(Guid MessageId, Guid SagaId, Guid CommandId, Guid PaymentId,
    string LoanId, string Amount, string Currency, DateOnly ReceivedOn)
{
    public const string Type = "payment.ApplyPaymentToLoan.v1";

    internal static ApplyPaymentToLoanMessage From(Envelope envelope)
    {
        try
        {
            var data = envelope.Data;
            var money = data["amount"];
            return new ApplyPaymentToLoanMessage(envelope.Id, Guid.Parse(Text(data, "sagaId")),
                Guid.Parse(Text(data, "commandId")), Guid.Parse(Text(data, "paymentId")), Text(data, "loanId"),
                Text(money, "amount"), Text(money, "currency"),
                DateOnly.ParseExact(Text(data, "receivedOn"), "yyyy-MM-dd", CultureInfo.InvariantCulture));
        }
        catch (Exception e) when (e is ArgumentException or FormatException or InvalidOperationException)
        {
            throw new MalformedMessageException("Malformed " + Type + ": " + e.Message, e);
        }
    }

    /// <summary>The loan id as a UUID, or the saga id when the text is no UUID, so the reply still has a uuid key.</summary>
    internal Guid ReplyKey() => Guid.TryParse(LoanId, out var loan) ? loan : SagaId;

    private static string Text(JsonNode? node, string field)
    {
        if (node is not JsonObject obj || obj[field] is not { } value)
        {
            throw new ArgumentException("missing " + field);
        }

        return value.ToString();
    }
}
