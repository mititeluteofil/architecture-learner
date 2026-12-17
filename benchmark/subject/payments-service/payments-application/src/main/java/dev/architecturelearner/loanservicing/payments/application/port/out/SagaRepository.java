package dev.architecturelearner.loanservicing.payments.application.port.out;

import dev.architecturelearner.loanservicing.payments.domain.model.PaymentId;
import dev.architecturelearner.loanservicing.payments.domain.model.SagaId;
import dev.architecturelearner.loanservicing.payments.domain.saga.PaymentAllocationSaga;

import java.time.Instant;
import java.util.List;
import java.util.Optional;

public interface SagaRepository {

    void insert(PaymentAllocationSaga saga);

    /** Stores the saga if it still has the version it was read with; throws SagaConcurrentModification if not. */
    void update(PaymentAllocationSaga saga);

    Optional<PaymentAllocationSaga> findById(SagaId id);

    Optional<PaymentAllocationSaga> findByPaymentId(PaymentId paymentId);

    /** Sagas waiting for loan-service whose deadline is at or before {@code now}, oldest deadline first. */
    List<SagaId> findDue(Instant now, int limit);
}
