package dev.architecturelearner.loanservicing.loan.bootstrap.memory;

import dev.architecturelearner.loanservicing.loan.application.port.out.IdempotencyStore.StoredResponse;
import org.junit.jupiter.api.Test;

import java.time.Clock;
import java.time.Duration;
import java.time.Instant;
import java.time.ZoneOffset;
import java.util.ArrayList;
import java.util.List;
import java.util.concurrent.CountDownLatch;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import java.util.concurrent.Future;
import java.util.concurrent.atomic.AtomicInteger;
import java.util.concurrent.atomic.AtomicReference;

import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

class InMemoryIdempotencyStoreTest {

    private static final Duration TTL = Duration.ofHours(24);

    private final MutableClock clock = new MutableClock();
    private final InMemoryIdempotencyStore store = new InMemoryIdempotencyStore(clock, TTL);

    private static StoredResponse response(String hash) {
        return new StoredResponse(hash, 200, null, "{}");
    }

    @Test
    void secondCallReturnsTheStoredResponseWithoutRunningTheAction() {
        AtomicInteger runs = new AtomicInteger();
        StoredResponse first = store.computeIfAbsent("k", () -> { runs.incrementAndGet(); return response("a"); });
        StoredResponse second = store.computeIfAbsent("k", () -> { runs.incrementAndGet(); return response("b"); });

        assertThat(second).isSameAs(first);
        assertThat(runs).hasValue(1);
    }

    @Test
    void differentKeysAreIndependent() {
        store.computeIfAbsent("a", () -> response("a"));
        assertThat(store.computeIfAbsent("b", () -> response("b")).requestHash()).isEqualTo("b");
    }

    @Test
    void entriesExpireAfter24Hours() {
        store.computeIfAbsent("k", () -> response("old"));

        clock.advance(TTL.minusSeconds(1));
        assertThat(store.computeIfAbsent("k", () -> response("new")).requestHash()).isEqualTo("old");

        clock.advance(Duration.ofSeconds(1));
        assertThat(store.computeIfAbsent("k", () -> response("new")).requestHash()).isEqualTo("new");
    }

    @Test
    void failuresAreNotStored() {
        assertThatThrownBy(() -> store.computeIfAbsent("k", () -> { throw new IllegalStateException("boom"); }))
                .isInstanceOf(IllegalStateException.class);

        assertThat(store.computeIfAbsent("k", () -> response("retry")).requestHash()).isEqualTo("retry");
    }

    @Test
    void concurrentCallsWithOneKeyRunTheActionOnce() throws Exception {
        int threads = 16;
        AtomicInteger runs = new AtomicInteger();
        CountDownLatch start = new CountDownLatch(1);
        ExecutorService pool = Executors.newFixedThreadPool(threads);
        try {
            List<Future<StoredResponse>> results = new ArrayList<>();
            for (int i = 0; i < threads; i++) {
                results.add(pool.submit(() -> {
                    start.await();
                    return store.computeIfAbsent("k", () -> {
                        runs.incrementAndGet();
                        sleep();
                        return response("a");
                    });
                }));
            }
            start.countDown();
            AtomicReference<StoredResponse> first = new AtomicReference<>();
            for (Future<StoredResponse> result : results) {
                first.compareAndSet(null, result.get());
                assertThat(result.get()).isSameAs(first.get());
            }
            assertThat(runs).hasValue(1);
        } finally {
            pool.shutdownNow();
        }
    }

    private static void sleep() {
        try {
            Thread.sleep(50);
        } catch (InterruptedException e) {
            Thread.currentThread().interrupt();
        }
    }

    private static final class MutableClock extends Clock {
        private Instant now = Instant.parse("2030-01-01T00:00:00Z");

        void advance(Duration by) {
            now = now.plus(by);
        }

        @Override
        public java.time.ZoneId getZone() {
            return ZoneOffset.UTC;
        }

        @Override
        public Clock withZone(java.time.ZoneId zone) {
            return this;
        }

        @Override
        public Instant instant() {
            return now;
        }
    }
}
