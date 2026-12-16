package dev.architecturelearner.loanservicing.loan.web.idempotency;

import java.time.Clock;
import java.time.Duration;
import java.time.Instant;
import java.util.Map;
import java.util.Optional;
import java.util.concurrent.ConcurrentHashMap;

/** In-memory store; entries expire 24 h after they were saved (ADR-0015). */
public final class InMemoryIdempotencyStore implements IdempotencyStore {

    static final Duration TTL = Duration.ofHours(24);

    private record Stored(Entry entry, Instant savedAt) {}

    private final Map<String, Stored> entries = new ConcurrentHashMap<>();
    private final Clock clock;

    public InMemoryIdempotencyStore(Clock clock) {
        this.clock = clock;
    }

    @Override
    public Optional<Entry> find(String key) {
        Stored stored = entries.get(key);
        if (stored == null) {
            return Optional.empty();
        }
        if (!clock.instant().isBefore(stored.savedAt().plus(TTL))) {
            entries.remove(key, stored);
            return Optional.empty();
        }
        return Optional.of(stored.entry());
    }

    @Override
    public void save(String key, Entry entry) {
        entries.put(key, new Stored(entry, clock.instant()));
    }
}
