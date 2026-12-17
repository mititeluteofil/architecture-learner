package dev.architecturelearner.loanservicing.payments.domain.error;

/** Two requests with the same key raced; the loser can simply retry. */
public final class DuplicateIdempotencyKey extends DomainException {
    public DuplicateIdempotencyKey(String key) {
        super("duplicate-idempotency-key", "Idempotency key " + key + " is being processed by another request");
    }
}
