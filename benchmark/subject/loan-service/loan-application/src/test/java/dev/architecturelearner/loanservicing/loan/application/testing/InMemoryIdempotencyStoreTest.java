package dev.architecturelearner.loanservicing.loan.application.testing;

import dev.architecturelearner.loanservicing.loan.application.port.out.IdempotencyStore.Entry;
import dev.architecturelearner.loanservicing.loan.application.port.out.IdempotencyStore.Response;
import org.junit.jupiter.api.Test;

import java.time.Clock;
import java.time.Duration;
import java.time.Instant;
import java.time.ZoneOffset;
import java.util.concurrent.CountDownLatch;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import java.util.concurrent.Future;
import java.util.concurrent.atomic.AtomicInteger;
import java.util.ArrayList;
import java.util.List;

import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

class InMemoryIdempotencyStoreTest {

    private static final class MutableClock extends Clock {
        private Instant now = Instant.parse("2026-01-01T00:00:00Z");

        void advance(Duration d) {
            now = now.plus(d);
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

    private final MutableClock clock = new MutableClock();
    private final InMemoryIdempotencyStore store = new InMemoryIdempotencyStore(clock);

    @Test
    void secondCallReplaysTheFirstResponseWithoutRunningAgain() {
        AtomicInteger runs = new AtomicInteger();
        Entry first = store.getOrStore("k", "h1", () -> {
            runs.incrementAndGet();
            return new Response(201, "{\"a\":1}");
        });
        Entry second = store.getOrStore("k", "h2", () -> {
            runs.incrementAndGet();
            return new Response(500, "other");
        });

        assertThat(runs).hasValue(1);
        assertThat(second).isEqualTo(first);
        assertThat(second.requestHash()).isEqualTo("h1");
    }

    @Test
    void aFailedFirstRequestStoresNothing() {
        assertThatThrownBy(() -> store.getOrStore("k", "h", () -> {
            throw new IllegalStateException("boom");
        })).isInstanceOf(IllegalStateException.class);

        assertThat(store.size()).isZero();
        Entry retry = store.getOrStore("k", "h", () -> new Response(200, "ok"));
        assertThat(retry.response().body()).isEqualTo("ok");
    }

    @Test
    void entriesExpireAfter24Hours() {
        store.getOrStore("k", "h", () -> new Response(200, "old"));

        clock.advance(Duration.ofHours(24).minusSeconds(1));
        assertThat(store.getOrStore("k", "h", () -> new Response(200, "new")).response().body()).isEqualTo("old");

        clock.advance(Duration.ofSeconds(1));
        assertThat(store.getOrStore("k", "h", () -> new Response(200, "new")).response().body()).isEqualTo("new");
    }

    @Test
    void expiredEntriesOfOtherKeysAreDropped() {
        store.getOrStore("a", "h", () -> new Response(200, "x"));
        clock.advance(Duration.ofHours(25));
        store.getOrStore("b", "h", () -> new Response(200, "y"));

        assertThat(store.size()).isEqualTo(1);
    }

    @Test
    void concurrentCallsWithOneKeyRunTheRequestOnce() throws Exception {
        int threads = 8;
        AtomicInteger runs = new AtomicInteger();
        CountDownLatch start = new CountDownLatch(1);
        ExecutorService pool = Executors.newFixedThreadPool(threads);
        try {
            List<Future<Entry>> results = new ArrayList<>();
            for (int i = 0; i < threads; i++) {
                results.add(pool.submit(() -> {
                    start.await();
                    return store.getOrStore("k", "h", () -> {
                        runs.incrementAndGet();
                        try {
                            Thread.sleep(50);
                        } catch (InterruptedException e) {
                            Thread.currentThread().interrupt();
                        }
                        return new Response(201, "once");
                    });
                }));
            }
            start.countDown();
            for (Future<Entry> f : results) {
                assertThat(f.get().response().body()).isEqualTo("once");
            }
        } finally {
            pool.shutdownNow();
        }
        assertThat(runs).hasValue(1);
    }
}
