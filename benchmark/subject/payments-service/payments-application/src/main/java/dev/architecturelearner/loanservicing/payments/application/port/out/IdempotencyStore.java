package dev.architecturelearner.loanservicing.payments.application.port.out;

import java.util.function.Supplier;

/** Remembers the response of the first request made with an idempotency key (ADR-0015). Kept for 24 hours. */
public interface IdempotencyStore {

    java.time.Duration RETENTION = java.time.Duration.ofHours(24);

    /**
     * Atomic per key. If a live entry exists it is returned and {@code firstRequest} is not run. Otherwise
     * {@code firstRequest} runs and its response is stored with {@code requestHash}. If it throws, nothing is stored.
     */
    Entry getOrStore(String key, String requestHash, Supplier<Response> firstRequest);

    record Response(int status, String body) {
    }

    record Entry(String requestHash, Response response) {
    }
}
