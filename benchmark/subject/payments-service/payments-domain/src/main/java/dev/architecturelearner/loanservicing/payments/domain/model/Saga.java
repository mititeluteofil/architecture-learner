package dev.architecturelearner.loanservicing.payments.domain.model;

import dev.architecturelearner.loanservicing.payments.domain.saga.SagaState;

import java.time.Instant;
import java.util.Objects;

/**
 * The persisted shape of a payment's allocation saga: id, payment, state, deadline and optimistic-lock version
 * (ADR-0023). {@code deadline} is when the sweeper acts next, or null when nothing is due.
 */
public record Saga(SagaId id, PaymentId paymentId, SagaState state, Instant deadline, long version) {

    public Saga {
        Objects.requireNonNull(id, "id");
        Objects.requireNonNull(paymentId, "paymentId");
        Objects.requireNonNull(state, "state");
    }

    public static Saga start(SagaId id, PaymentId paymentId) {
        return new Saga(id, paymentId, new SagaState.Received(), null, 0);
    }

    public Saga moveTo(SagaState next, Instant newDeadline) {
        return new Saga(id, paymentId, next, newDeadline, version);
    }

    public boolean isDue(Instant now) {
        return deadline != null && !deadline.isAfter(now);
    }
}
