package dev.architecturelearner.loanservicing.loan.adapter.persistence;

import com.fasterxml.jackson.databind.ObjectMapper;
import dev.architecturelearner.loanservicing.loan.application.port.out.IdempotencyStore.StoredResponse;
import org.junit.jupiter.api.Test;
import org.springframework.jdbc.core.simple.JdbcClient;

import java.time.Clock;
import java.time.Duration;
import java.time.Instant;
import java.time.ZoneId;
import java.time.ZoneOffset;
import java.util.ArrayList;
import java.util.List;
import java.util.UUID;
import java.util.concurrent.CountDownLatch;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import java.util.concurrent.Future;
import java.util.concurrent.atomic.AtomicInteger;

import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

class JdbcIdempotencyStoreTest {

    private static final Duration TTL = Duration.ofHours(24);

    private static final class MutableClock extends Clock {
        private Instant now = Instant.parse("2024-05-01T10:00:00Z");

        @Override public ZoneId getZone() { return ZoneOffset.UTC; }
        @Override public Clock withZone(ZoneId zone) { return this; }
        @Override public Instant instant() { return now; }
        void advance(Duration d) { now = now.plus(d); }
    }

    private final JdbcClient jdbc = PostgresSupport.jdbc();
    private final MutableClock clock = new MutableClock();
    private final JdbcIdempotencyStore store = new JdbcIdempotencyStore(jdbc, PostgresSupport.transaction(),
            new ObjectMapper(), clock, TTL);

    private static String newKey() {
        return "test|" + UUID.randomUUID();
    }

    private static StoredResponse response(String hash, String location) {
        return new StoredResponse(hash, 201, location, "{\"id\":\"1\"}");
    }

    @Test
    void aReplayReturnsTheStoredResponseWithoutRunningTheAction() {
        String key = newKey();
        AtomicInteger runs = new AtomicInteger();
        StoredResponse first = store.computeIfAbsent(key, () -> {
            runs.incrementAndGet();
            return response("h1", "/v1/loans/1");
        });
        StoredResponse replay = store.computeIfAbsent(key, () -> {
            runs.incrementAndGet();
            return response("other", null);
        });
        assertThat(runs).hasValue(1);
        assertThat(replay).isEqualTo(first);
        assertThat(replay.location()).isEqualTo("/v1/loans/1");
        assertThat(replay.body()).isEqualTo("{\"id\":\"1\"}");
    }

    @Test
    void aMissingLocationStaysNull() {
        String key = newKey();
        store.computeIfAbsent(key, () -> response("h", null));
        assertThat(store.computeIfAbsent(key, () -> response("x", "/nope")).location()).isNull();
    }

    @Test
    void anExpiredKeyRunsTheActionAgainAndIsOverwritten() {
        String key = newKey();
        store.computeIfAbsent(key, () -> response("old", null));
        clock.advance(TTL.minusSeconds(1));
        assertThat(store.computeIfAbsent(key, () -> response("never", null)).requestHash()).isEqualTo("old");

        clock.advance(Duration.ofSeconds(2));
        assertThat(store.computeIfAbsent(key, () -> response("new", null)).requestHash()).isEqualTo("new");
        assertThat(store.computeIfAbsent(key, () -> response("never", null)).requestHash()).isEqualTo("new");
        assertThat(jdbc.sql("SELECT count(*) FROM idempotency_keys WHERE key = :k").param("k", key)
                .query(Long.class).single()).isEqualTo(1L);
    }

    @Test
    void aFailingActionStoresNothing() {
        String key = newKey();
        assertThatThrownBy(() -> store.computeIfAbsent(key, () -> {
            throw new IllegalStateException("boom");
        })).isInstanceOf(IllegalStateException.class).hasMessage("boom");
        assertThat(store.computeIfAbsent(key, () -> response("retry", null)).requestHash()).isEqualTo("retry");
    }

    @Test
    void concurrentCallsWithOneKeyRunTheActionOnce() throws Exception {
        String key = newKey();
        int callers = 8;
        AtomicInteger runs = new AtomicInteger();
        CountDownLatch start = new CountDownLatch(1);
        ExecutorService pool = Executors.newFixedThreadPool(callers);
        try {
            List<Future<StoredResponse>> results = new ArrayList<>();
            for (int i = 0; i < callers; i++) {
                results.add(pool.submit(() -> {
                    start.await();
                    return store.computeIfAbsent(key, () -> {
                        runs.incrementAndGet();
                        sleep();
                        return response("h", "/v1/loans/1");
                    });
                }));
            }
            start.countDown();
            for (Future<StoredResponse> result : results) {
                assertThat(result.get().requestHash()).isEqualTo("h");
            }
        } finally {
            pool.shutdownNow();
        }
        assertThat(runs).hasValue(1);
    }

    private static void sleep() {
        try {
            Thread.sleep(200);
        } catch (InterruptedException e) {
            Thread.currentThread().interrupt();
        }
    }
}
