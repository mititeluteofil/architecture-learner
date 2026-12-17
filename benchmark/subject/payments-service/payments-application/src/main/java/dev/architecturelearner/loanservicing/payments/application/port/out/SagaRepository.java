package dev.architecturelearner.loanservicing.payments.application.port.out;

import dev.architecturelearner.loanservicing.payments.domain.saga.PaymentAllocationSaga;

import java.time.Instant;
import java.util.List;
import java.util.Optional;
import java.util.UUID;

public interface SagaRepository {

    /**
     * Inserts a saga of version 0, or updates a stored one if its version is still the one the saga was loaded with.
     * Otherwise it throws {@code ConcurrentModification}, and nothing is written.
     */
    void save(PaymentAllocationSaga saga);

    Optional<PaymentAllocationSaga> findById(UUID id);

    Optional<PaymentAllocationSaga> findByPaymentId(UUID paymentId);

    /**
     * Locks up to {@code limit} sagas that wait for the loan and whose deadline is not after {@code now}, skipping
     * those another sweeper holds. The lock lasts until the surrounding transaction ends.
     */
    List<PaymentAllocationSaga> lockTimedOut(Instant now, int limit);
}
