using System.Diagnostics;
using System.Globalization;
using System.Text.Json.Nodes;
using LoanServicing.Loans.Domain.Model;

namespace LoanServicing.Loans.Adapter.Messaging;

/// <summary>The replies loan-service sends to payments-service on <c>loan.replies.v1</c>; schemas in contracts/messages.</summary>
public static class LoanReplies
{
    public const string PaymentApplied = "loan.PaymentAppliedToLoan.v1";
    public const string PaymentRejected = "loan.PaymentRejectedByLoan.v1";

    public enum Reason
    {
        LoanClosed,
        CurrencyMismatch,
        NotFound,
    }

    public static bool IsReply(string eventType) => eventType is PaymentApplied or PaymentRejected;

    /// <summary>The value on the wire: <c>LOAN_CLOSED</c>, <c>CURRENCY_MISMATCH</c>, <c>NOT_FOUND</c>.</summary>
    public static string Wire(Reason reason) => reason switch
    {
        Reason.LoanClosed => "LOAN_CLOSED",
        Reason.CurrencyMismatch => "CURRENCY_MISMATCH",
        Reason.NotFound => "NOT_FOUND",
        _ => throw new UnreachableException(),
    };

    /// <summary>JSON text of the envelope's <c>data</c> for <see cref="PaymentApplied"/>.</summary>
    public static string Applied(ApplyPaymentToLoanMessage command, PaymentApplication result, DateOnly on)
    {
        var data = Base(command);
        data["applied"] = MoneyNode(result.Applied);
        data["excess"] = MoneyNode(result.Excess);
        data["on"] = on.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        return data.ToJsonString();
    }

    /// <summary>JSON text of the envelope's <c>data</c> for <see cref="PaymentRejected"/>.</summary>
    public static string Rejected(ApplyPaymentToLoanMessage command, Reason reason)
    {
        var data = Base(command);
        data["reason"] = Wire(reason);
        return data.ToJsonString();
    }

    public static string Headers(string type) => new JsonObject { ["ce_type"] = type }.ToJsonString();

    private static JsonObject Base(ApplyPaymentToLoanMessage command) => new()
    {
        ["sagaId"] = command.SagaId.ToString(),
        ["commandId"] = command.CommandId.ToString(),
        ["paymentId"] = command.PaymentId.ToString(),
        ["loanId"] = command.LoanId,
    };

    private static JsonObject MoneyNode(Money money) => new()
    {
        ["amount"] = money.Amount.ToString(CultureInfo.InvariantCulture),
        ["currency"] = money.Currency.Code,
    };
}
