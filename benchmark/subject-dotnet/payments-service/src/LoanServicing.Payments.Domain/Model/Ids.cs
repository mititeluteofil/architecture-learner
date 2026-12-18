namespace LoanServicing.Payments.Domain.Model;

/// <summary>The loan a payment is for. Owned by loan-service; here it is only a reference (ADR-0022).</summary>
public sealed record LoanId(Guid Value)
{
    public override string ToString() => Value.ToString();
}

/// <summary>A payment received by payments-service.</summary>
public sealed record PaymentId(Guid Value)
{
    public static PaymentId NewId() => new(Guid.NewGuid());

    public override string ToString() => Value.ToString();
}

/// <summary>One run of the payment allocation saga.</summary>
public sealed record SagaId(Guid Value)
{
    public static SagaId NewId() => new(Guid.NewGuid());

    public override string ToString() => Value.ToString();
}

/// <summary>Identifies the ApplyPaymentToLoan command; a resend keeps it, so loan-service can deduplicate.</summary>
public sealed record CommandId(Guid Value)
{
    public static CommandId NewId() => new(Guid.NewGuid());

    public override string ToString() => Value.ToString();
}

/// <summary>A refund; its id is derived from the saga id, so a retry never issues a second refund.</summary>
public sealed record RefundId(Guid Value)
{
    public static RefundId NewId() => new(Guid.NewGuid());

    public override string ToString() => Value.ToString();
}
