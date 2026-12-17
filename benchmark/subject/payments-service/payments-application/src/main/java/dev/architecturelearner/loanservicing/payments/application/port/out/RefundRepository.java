package dev.architecturelearner.loanservicing.payments.application.port.out;

import dev.architecturelearner.loanservicing.payments.domain.model.PaymentId;
import dev.architecturelearner.loanservicing.payments.domain.model.Refund;
import dev.architecturelearner.loanservicing.payments.domain.model.RefundId;

import java.time.Instant;
import java.util.List;

public interface RefundRepository {

    /** A refund with that id already exists: nothing happens (ids are derived from the saga id). */
    void insertIfAbsent(Refund refund);

    List<Refund> findPending(int limit);

    List<Refund> findForPayment(PaymentId paymentId);

    /** Marks a pending refund issued; false if it already was, so only one worker follows up. */
    boolean markIssued(RefundId id, Instant at);

    void recordFailure(RefundId id, String error);
}
