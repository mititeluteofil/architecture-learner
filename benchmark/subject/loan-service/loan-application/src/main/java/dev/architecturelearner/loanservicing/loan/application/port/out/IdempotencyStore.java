package dev.architecturelearner.loanservicing.loan.application.port.out;

import java.util.function.Supplier;

/**
 * Remembers the response of the first request made with an idempotency key (ADR-0015).
 * Entries are kept for 24 hours.
 */
public interface IdempotencyStore {

    /** How long a stored response is kept. */
    java.time.Duration RETENTION = java.time.Duration.ofHours(24);

    /**
     * Atomic per key. If a live entry exists for {@code key} it is returned and {@code firstRequest} is not run.
     * Otherwise {@code firstRequest} runs, its response is stored with {@code requestHash} and returned. Concurrent
     * calls with the same key wait for the first one. If {@code firstRequest} throws, nothing is stored and the
     * exception propagates, so the client may retry with the same key.
     * <p>
     * The caller compares {@link Entry#requestHash()} with its own hash to detect a key reused for another request.
     */
    Entry getOrStore(String key, String requestHash, Supplier<Response> firstRequest);

    /** A response to replay: status plus serialized body ({@code null} when there is none). */
    record Response(int status, String body) {
    }

    /** What is stored for a key. */
    record Entry(String requestHash, Response response) {
    }
}
