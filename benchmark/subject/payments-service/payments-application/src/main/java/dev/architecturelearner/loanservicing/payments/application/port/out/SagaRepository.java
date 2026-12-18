package dev.architecturelearner.loanservicing.payments.application.port.out;

import dev.architecturelearner.loanservicing.payments.domain.model.PaymentId;
import dev.architecturelearner.loanservicing.payments.domain.model.Saga;
import dev.architecturelearner.loanservicing.payments.domain.model.SagaId;

import java.time.Instant;
import java.util.List;
import java.util.Optional;

public interface SagaRepository {

    void insert(Saga saga);

    Optional<Saga> findByPaymentId(PaymentId paymentId);

    /** Loads and locks the saga for the rest of the transaction, so replies and the sweeper take turns. */
    Optional<Saga> lockById(SagaId id);

    /** Writes the new state; fails with ConcurrentModification if the stored version is not {@code saga.version()}. */
    void update(Saga saga);

    List<SagaId> findDueAwaitingLoan(Instant now, int limit);

    List<SagaId> findDueRefunds(Instant now, int limit);
}
