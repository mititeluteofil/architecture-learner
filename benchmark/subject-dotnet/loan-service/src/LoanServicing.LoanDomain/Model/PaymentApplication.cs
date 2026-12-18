namespace LoanServicing.LoanDomain.Model;

/// <summary>Result of <see cref="Loan.ApplyPayment"/>: amounts are in the loan's currency (ADR-0026).</summary>
public sealed record PaymentApplication : IEquatable<PaymentApplication>
{
    public PaymentApplication(PaymentId paymentId, Money applied, Money excess, IReadOnlyList<InstallmentAllocation> lines)
    {
        ArgumentNullException.ThrowIfNull(paymentId);
        ArgumentNullException.ThrowIfNull(applied);
        ArgumentNullException.ThrowIfNull(excess);
        PaymentId = paymentId;
        Applied = applied;
        Excess = excess;
        Lines = ValueList.Copy(lines);
    }

    public PaymentId PaymentId { get; }

    public Money Applied { get; }

    public Money Excess { get; }

    public IReadOnlyList<InstallmentAllocation> Lines { get; }

    public bool Equals(PaymentApplication? other) =>
        other is not null && PaymentId.Equals(other.PaymentId) && Applied.Equals(other.Applied)
        && Excess.Equals(other.Excess) && ValueList.SameElements(Lines, other.Lines);

    public override int GetHashCode() => HashCode.Combine(PaymentId, Applied, Excess, ValueList.Hash(Lines));

    public override string ToString() =>
        "PaymentApplication[paymentId=" + PaymentId + ", applied=" + Applied + ", excess=" + Excess
        + ", lines=" + ValueList.Text(Lines) + "]";
}
