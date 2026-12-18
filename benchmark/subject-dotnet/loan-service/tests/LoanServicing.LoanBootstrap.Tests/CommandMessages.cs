using System.Globalization;

namespace LoanServicing.LoanBootstrap.Tests;

/// <summary>Builds <c>payments.ApplyPaymentToLoan.v1</c> envelopes the way payments-service sends them (ADR-0021).</summary>
internal static class CommandMessages
{
    internal static string ApplyPayment(Guid envelopeId, Guid commandId, Guid sagaId, Guid paymentId, string loanId,
        string amount, string currency)
    {
        string time = DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
        string today = DateOnly.FromDateTime(DateTime.UtcNow).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        return $$$"""
            {"id":"{{{envelopeId}}}","type":"payments.ApplyPaymentToLoan.v1","source":"/payments-service","subject":"{{{loanId}}}",
             "time":"{{{time}}}","dataschema":"https://schemas.loan-servicing.example/events/payments/ApplyPaymentToLoan.v1.json",
             "data":{"sagaId":"{{{sagaId}}}","commandId":"{{{commandId}}}","paymentId":"{{{paymentId}}}","loanId":"{{{loanId}}}",
                     "amount":{"amount":"{{{amount}}}","currency":"{{{currency}}}"},"receivedOn":"{{{today}}}"}}
            """;
    }
}
