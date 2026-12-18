namespace LoanServicing.LoanService.Adapter.Web;

/// <summary>The loan payment endpoint was moved to payments-service (ADR-0022); answered with 410.</summary>
public sealed class PaymentsMoved()
    : Exception("Payments are taken by payments-service: use " + PaymentsEndpoint + " with the loanId in the body")
{
    public const string ErrorCode = "payments-moved";
    public const string PaymentsEndpoint = "POST /v1/payments";

    public string Code => ErrorCode;
}
