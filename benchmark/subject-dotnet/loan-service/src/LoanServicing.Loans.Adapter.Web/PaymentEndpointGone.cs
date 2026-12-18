namespace LoanServicing.Loans.Adapter.Web;

/// <summary><c>POST /v1/loans/{id}/payments</c> moved to payments-service <c>POST /v1/payments</c>.</summary>
internal sealed class PaymentEndpointGone() : Exception(
    "Payments are no longer applied through loan-service; send them to " + AlternatePath)
{
    internal const string AlternatePath = "/v1/payments";

    public string Alternate => AlternatePath;
}
