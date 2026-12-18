package dev.architecturelearner.loanservicing.payments.adapter.web;

/** An Idempotency-Key was reused for a different request (ADR-0015); answered with 422. */
public final class IdempotencyConflict extends RuntimeException {

    public static final String CODE = "idempotency-conflict";

    public IdempotencyConflict(String key) {
        super("Idempotency-Key '" + key + "' was already used for a different request");
    }
}
