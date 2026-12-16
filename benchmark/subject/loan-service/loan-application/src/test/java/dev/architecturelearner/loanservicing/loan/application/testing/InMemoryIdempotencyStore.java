package dev.architecturelearner.loanservicing.loan.application.testing;

import dev.architecturelearner.loanservicing.loan.application.port.out.IdempotencyStore;

import java.time.Clock;
import java.time.Instant;
import java.util.Map;
import java.util.Objects;
import java.util.concurrent.ConcurrentHashMap;
import java.util.function.Supplier;

public final class InMemoryIdempotencyStore implements IdempotencyStore {

    private record Stored(Entry entry, Instant expiresAt) {
    }

    private final Map<String, Stored> entries = new ConcurrentHashMap<>();
    private final Clock clock;

    public InMemoryIdempotencyStore(Clock clock) {
        this.clock = Objects.requireNonNull(clock, "clock");
    }

    @Override
    public Entry getOrStore(String key, String requestHash, Supplier<Response> firstRequest) {
        Objects.requireNonNull(key, "key");
        Objects.requireNonNull(requestHash, "requestHash");
        Objects.requireNonNull(firstRequest, "firstRequest");
        Instant now = clock.instant();
        // compute() is atomic per key; an exception from firstRequest leaves the map unchanged.
        Stored stored = entries.compute(key, (k, existing) -> {
            if (existing != null && existing.expiresAt().isAfter(now)) {
                return existing;
            }
            Response response = firstRequest.get();
            return new Stored(new Entry(requestHash, response), now.plus(RETENTION));
        });
        entries.values().removeIf(s -> !s.expiresAt().isAfter(now));
        return stored.entry();
    }

    public int size() {
        return entries.size();
    }
}
