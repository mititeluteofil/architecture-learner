namespace LoanServicing.PaymentsDomain.Model;

/// <summary>The loan a payment is for. Loans belong to loan-service; payments only holds the id (ADR-0022).</summary>
public sealed record LoanId(Guid Value)
{
    public override string ToString() => Value.ToString();
}
