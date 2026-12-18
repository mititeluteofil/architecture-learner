package dev.architecturelearner.loanservicing.loan.web.idempotency;

/** The Idempotency-Key was already used with a different request. */
public final class IdempotencyConflict extends RuntimeException {

    public IdempotencyConflict(String key) {
        super("Idempotency-Key '" + key + "' was already used with a different request");
    }
}
