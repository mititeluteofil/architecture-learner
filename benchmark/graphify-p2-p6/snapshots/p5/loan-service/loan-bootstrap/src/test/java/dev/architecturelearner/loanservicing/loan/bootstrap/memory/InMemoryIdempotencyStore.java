package dev.architecturelearner.loanservicing.loan.bootstrap.memory;

import dev.architecturelearner.loanservicing.loan.application.port.out.IdempotencyStore;

import java.time.Clock;
import java.time.Duration;
import java.time.Instant;
import java.util.concurrent.ConcurrentHashMap;
import java.util.function.Supplier;

/** Thread-safe, expiring store (ADR-0015). Test double: production uses the {@code idempotency_keys} table (P5). */
public final class InMemoryIdempotencyStore implements IdempotencyStore {

    private record Entry(StoredResponse response, Instant expiresAt) {}

    private final ConcurrentHashMap<String, Entry> entries = new ConcurrentHashMap<>();
    private final Clock clock;
    private final Duration ttl;

    public InMemoryIdempotencyStore(Clock clock, Duration ttl) {
        this.clock = clock;
        this.ttl = ttl;
    }

    /**
     * {@code compute} holds the key's lock while {@code action} runs, so concurrent calls with one key run it
     * once. If {@code action} throws, the map is left unchanged and nothing is stored.
     */
    @Override
    public StoredResponse computeIfAbsent(String key, Supplier<StoredResponse> action) {
        Instant now = clock.instant();
        return entries.compute(key, (k, existing) -> {
            if (existing != null && now.isBefore(existing.expiresAt())) {
                return existing;
            }
            return new Entry(action.get(), now.plus(ttl));
        }).response();
    }
}
