using LoanServicing.PaymentsDomain.Model;

namespace LoanServicing.PaymentsApplication.Port.In;

public interface IGetPayment
{
    View Execute(PaymentId id);

    /// <summary>Where the allocation stands. RECEIVED, AWAITING_LOAN and REFUND_PENDING are in progress.</summary>
    enum Status
    {
        RECEIVED,
        AWAITING_LOAN,
        REFUND_PENDING,
        COMPLETED,
        REFUNDED,
        FAILED,
    }

    /// <summary><c>Refunded</c> is set once the refund was made: the excess when COMPLETED, everything when REFUNDED.</summary>
    sealed record View(Payment Payment, Status Status, Money? Refunded);
}
