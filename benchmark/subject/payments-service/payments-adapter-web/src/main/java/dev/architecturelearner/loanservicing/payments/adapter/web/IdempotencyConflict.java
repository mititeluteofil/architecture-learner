package dev.architecturelearner.loanservicing.payments.adapter.web;

/** An idempotency key was reused with a different request body (ADR-0015); mapped to 422. */
public final class IdempotencyConflict extends RuntimeException {

    public IdempotencyConflict(String key) {
        super("Idempotency key '" + key + "' was already used with a different request");
    }
}
