package dev.architecturelearner.loanservicing.payments.application.port.out;

import dev.architecturelearner.loanservicing.payments.domain.model.Money;

import java.util.List;
import java.util.UUID;

/** The {@code refunds} table: the saga's {@code RequestRefund} action, and the worker's queue. */
public interface RefundRequests {

    /** A refund waiting for the gateway. */
    record Refund(UUID id, UUID paymentId, UUID sagaId, Money amount, int attempts) {
    }

    /** Records a refund as REQUESTED; asking twice for the same id changes nothing. */
    void request(UUID refundId, UUID paymentId, UUID sagaId, Money amount);

    /** Locks REQUESTED refunds, oldest first, skipping those another worker holds. */
    List<Refund> lockRequested(int limit);

    void markIssued(UUID refundId);

    /** Counts a failed attempt; the refund stays REQUESTED. */
    void recordFailure(UUID refundId);
}
