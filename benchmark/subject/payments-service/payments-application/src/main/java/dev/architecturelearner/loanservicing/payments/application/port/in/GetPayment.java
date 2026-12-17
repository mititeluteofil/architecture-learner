package dev.architecturelearner.loanservicing.payments.application.port.in;

import dev.architecturelearner.loanservicing.payments.domain.model.Money;
import dev.architecturelearner.loanservicing.payments.domain.model.Payment;
import dev.architecturelearner.loanservicing.payments.domain.model.PaymentId;

public interface GetPayment {

    View execute(PaymentId id);

    /** Where the allocation stands. RECEIVED, AWAITING_LOAN and REFUND_PENDING are in progress. */
    enum Status { RECEIVED, AWAITING_LOAN, REFUND_PENDING, COMPLETED, REFUNDED, FAILED }

    /** {@code refunded} is set once the refund was made: the excess when COMPLETED, everything when REFUNDED. */
    record View(Payment payment, Status status, Money refunded) {}
}
