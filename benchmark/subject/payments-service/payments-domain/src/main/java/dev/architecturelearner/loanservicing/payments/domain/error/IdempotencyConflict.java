package dev.architecturelearner.loanservicing.payments.domain.error;

/** An Idempotency-Key was reused with a different request. */
public final class IdempotencyConflict extends DomainException {
    public IdempotencyConflict(String key) {
        super("idempotency-conflict", "Idempotency key " + key + " was already used with a different request");
    }
}
