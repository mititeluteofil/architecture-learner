using LoanServicing.Payments.Domain.Model;

namespace LoanServicing.Payments.Domain.Saga;

/// <summary>
/// Where a payment is in its allocation saga (ADR-0023). Closed hierarchy (the private constructor means no subtype
/// can exist outside this type), so PaymentAllocationSaga.Handle is one exhaustive switch.
/// </summary>
public abstract record SagaState
{
    private SagaState()
    {
    }

    /// <summary>Stored in payment_sagas.state.</summary>
    public abstract string Code { get; }

    /// <summary>Stored in payment_sagas.step: the state with its detail, for the one state that has detail.</summary>
    public virtual string Step => Code;

    /// <summary>Rebuilds the state from the stored state and step columns.</summary>
    public static SagaState Of(string code, string? step)
    {
        // if-chain, not a string switch: the compiler's string-hash helper lives outside the System namespace.
        if (code == "RECEIVED")
        {
            return new Received();
        }

        if (code == "AWAITING_LOAN")
        {
            return new AwaitingLoan();
        }

        if (code == "APPLIED")
        {
            return new Applied();
        }

        if (code == "REFUND_PENDING")
        {
            return new RefundPending(Enum.Parse<RefundCause>(step!["REFUND_".Length..]));
        }

        if (code == "COMPLETED")
        {
            return new Completed();
        }

        if (code == "REFUNDED")
        {
            return new Refunded();
        }

        if (code == "FAILED")
        {
            return new Failed();
        }

        throw new ArgumentException($"Unknown saga state {code}", nameof(code));
    }

    /// <summary>The payment is stored; the command to loan-service is not sent yet.</summary>
    public sealed record Received : SagaState
    {
        public override string Code => "RECEIVED";
    }

    /// <summary>The command is out; waiting for loan-service's reply. The only state a timeout acts on.</summary>
    public sealed record AwaitingLoan : SagaState
    {
        public override string Code => "AWAITING_LOAN";
    }

    /// <summary>The loan took (some of) the payment; the saga decides between completing and refunding the excess.</summary>
    public sealed record Applied : SagaState
    {
        public override string Code => "APPLIED";
    }

    /// <summary>A refund was requested (the excess, or all of the payment) and is not issued yet.</summary>
    public sealed record RefundPending(RefundCause Cause) : SagaState
    {
        public override string Code => "REFUND_PENDING";

        public override string Step => $"REFUND_{Cause}";
    }

    /// <summary>Applied in full, or applied with the excess refunded.</summary>
    public sealed record Completed : SagaState
    {
        public override string Code => "COMPLETED";
    }

    /// <summary>The loan refused the payment and all of it went back.</summary>
    public sealed record Refunded : SagaState
    {
        public override string Code => "REFUNDED";
    }

    /// <summary>No reply after every resend. A reply that still arrives is honoured, so no money stays stuck.</summary>
    public sealed record Failed : SagaState
    {
        public override string Code => "FAILED";
    }
}
