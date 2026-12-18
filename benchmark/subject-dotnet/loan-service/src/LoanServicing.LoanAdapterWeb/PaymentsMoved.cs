namespace LoanServicing.LoanAdapterWeb;

/// <summary>The removed <c>POST /v1/loans/{id}/payments</c> was called; payments-service owns payment intake (ADR-0022).</summary>
internal sealed class PaymentsMoved : Exception
{
    internal PaymentsMoved() : base("Payments are taken by payments-service: use POST /v1/payments")
    {
    }
}
