namespace LoanServicing.LoanService.Domain.Model;

/// <summary>
/// Result of a payment (ADR-0026): the part applied, the excess to refund, and the per-installment
/// lines. Equality compares the lines element by element, like <c>List.equals</c>.
/// </summary>
public sealed record PaymentApplication
{
    public PaymentId PaymentId { get; }

    public Money Applied { get; }

    public Money Excess { get; }

    public IReadOnlyList<InstallmentAllocation> Lines { get; }

    public PaymentApplication(PaymentId paymentId, Money applied, Money excess, IReadOnlyList<InstallmentAllocation> lines)
    {
        ArgumentNullException.ThrowIfNull(paymentId);
        ArgumentNullException.ThrowIfNull(applied);
        ArgumentNullException.ThrowIfNull(excess);
        ArgumentNullException.ThrowIfNull(lines);
        PaymentId = paymentId;
        Applied = applied;
        Excess = excess;
        Lines = Array.AsReadOnly(lines.ToArray());
    }

    public bool Equals(PaymentApplication? other) =>
        other is not null
        && PaymentId.Equals(other.PaymentId)
        && Applied.Equals(other.Applied)
        && Excess.Equals(other.Excess)
        && Lines.SequenceEqual(other.Lines);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(PaymentId);
        hash.Add(Applied);
        hash.Add(Excess);
        foreach (var line in Lines)
        {
            hash.Add(line);
        }

        return hash.ToHashCode();
    }
}
