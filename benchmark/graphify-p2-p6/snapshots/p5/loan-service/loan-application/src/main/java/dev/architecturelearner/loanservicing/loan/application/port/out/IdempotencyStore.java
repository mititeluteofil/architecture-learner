package dev.architecturelearner.loanservicing.loan.application.port.out;

import java.util.function.Supplier;

/**
 * Stores the first response of a POST under its idempotency key (ADR-0015). In memory in P4, a table in P5.
 */
public interface IdempotencyStore {

    /**
     * Returns the response stored under {@code key}, or runs {@code action} and stores its result. Atomic per
     * key: concurrent calls with one key run {@code action} once. If {@code action} throws, nothing is stored
     * and the exception propagates.
     */
    StoredResponse computeIfAbsent(String key, Supplier<StoredResponse> action);

    /** What is replayed: the SHA-256 of the request (hex), the HTTP status, an optional Location and the body. */
    record StoredResponse(String requestHash, int status, String location, String body) {}
}
