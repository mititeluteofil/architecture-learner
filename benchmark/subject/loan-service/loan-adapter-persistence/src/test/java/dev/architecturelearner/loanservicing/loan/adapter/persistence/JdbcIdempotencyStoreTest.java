package dev.architecturelearner.loanservicing.loan.adapter.persistence;

import dev.architecturelearner.loanservicing.loan.application.port.out.IdempotencyStore;
import dev.architecturelearner.loanservicing.loan.application.port.out.IdempotencyStore.Entry;
import dev.architecturelearner.loanservicing.loan.application.port.out.IdempotencyStore.Response;
import org.junit.jupiter.api.BeforeEach;
import org.junit.jupiter.api.Test;

import java.time.Clock;
import java.time.Duration;
import java.time.Instant;
import java.time.ZoneOffset;
import java.util.concurrent.CountDownLatch;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import java.util.concurrent.Future;
import java.util.concurrent.TimeUnit;
import java.util.concurrent.atomic.AtomicInteger;

import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

class JdbcIdempotencyStoreTest {

    /** A clock the test moves by hand. */
    private static final class MovableClock extends Clock {
        private volatile Instant now = Instant.parse("2026-03-01T10:00:00Z");

        @Override
        public ZoneOffset getZone() {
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

        void advance(Duration duration) {
            now = now.plus(duration);
        }
    }

    private final PostgresFixture db = new PostgresFixture();
    private final MovableClock clock = new MovableClock();
    private final IdempotencyStore store = db.idempotencyStore(clock);

    @BeforeEach
    void clean() {
        db.clean();
    }

    @Test
    void theFirstRequestRunsAndAReplayReturnsTheStoredResponseWithoutRunning() {
        AtomicInteger runs = new AtomicInteger();

        Entry first = store.getOrStore("k1", "hash-a", () -> {
            runs.incrementAndGet();
            return new Response(201, "{\"id\":\"abc\"}");
        });
        Entry replay = store.getOrStore("k1", "hash-a", () -> {
            runs.incrementAndGet();
            return new Response(500, null);
        });

        assertThat(runs).hasValue(1);
        assertThat(first.response()).isEqualTo(new Response(201, "{\"id\":\"abc\"}"));
        assertThat(replay.requestHash()).isEqualTo("hash-a");
        assertThat(replay.response().status()).isEqualTo(201);
        assertThat(replay.response().body()).contains("\"id\"").contains("abc");
    }

    @Test
    void aDifferentHashIsReturnedSoTheCallerCanRejectTheReuse() {
        store.getOrStore("k1", "hash-a", () -> new Response(200, null));

        Entry again = store.getOrStore("k1", "hash-b", () -> new Response(200, null));

        assertThat(again.requestHash()).isEqualTo("hash-a");
    }

    @Test
    void aResponseWithoutABodyIsStoredAndReplayed() {
        store.getOrStore("k1", "h", () -> new Response(202, null));

        assertThat(store.getOrStore("k1", "h", () -> new Response(500, "x")).response())
                .isEqualTo(new Response(202, null));
    }

    @Test
    void aFailedFirstRequestStoresNothingAndTheKeyCanBeRetried() {
        assertThatThrownBy(() -> store.getOrStore("k1", "h", () -> {
            throw new IllegalStateException("boom");
        })).hasMessage("boom");
        assertThat(db.count("idempotency_keys")).isZero();

        Entry retry = store.getOrStore("k1", "h", () -> new Response(200, "{}"));

        assertThat(retry.response().status()).isEqualTo(200);
        assertThat(db.count("idempotency_keys")).isEqualTo(1);
    }

    @Test
    void theUseCaseAndTheStoredResponseCommitOrRollBackTogether() {
        assertThatThrownBy(() -> store.getOrStore("k1", "h", () -> {
            db.jdbc.sql("INSERT INTO outbox (id, aggregate_type, aggregate_id, event_type, payload, headers, occurred_at)"
                    + " VALUES (gen_random_uuid(), 'Loan', gen_random_uuid(), 't', '{}', '{}', now())").update();
            throw new IllegalStateException("fails after writing");
        })).isInstanceOf(IllegalStateException.class);
        assertThat(db.count("outbox")).as("work of the failed request").isZero();

        store.getOrStore("k2", "h", () -> {
            db.jdbc.sql("INSERT INTO outbox (id, aggregate_type, aggregate_id, event_type, payload, headers, occurred_at)"
                    + " VALUES (gen_random_uuid(), 'Loan', gen_random_uuid(), 't', '{}', '{}', now())").update();
            return new Response(200, null);
        });
        assertThat(db.count("outbox")).isEqualTo(1);
        assertThat(db.count("idempotency_keys")).isEqualTo(1);
    }

    @Test
    void anEntryExpiresAfter24HoursAndTheKeyCanBeUsedAgain() {
        store.getOrStore("k1", "old", () -> new Response(200, "{\"n\":1}"));

        clock.advance(Duration.ofHours(23).plusMinutes(59));
        assertThat(store.getOrStore("k1", "new", () -> new Response(200, "{\"n\":2}")).requestHash())
                .isEqualTo("old");

        clock.advance(Duration.ofMinutes(2));
        Entry fresh = store.getOrStore("k1", "new", () -> new Response(201, "{\"n\":2}"));

        assertThat(fresh.requestHash()).isEqualTo("new");
        assertThat(fresh.response().status()).isEqualTo(201);
        assertThat(db.count("idempotency_keys")).isEqualTo(1);
    }

    @Test
    void concurrentCallsWithTheSameKeyWaitForTheFirstAndReplayItsResponse() throws Exception {
        AtomicInteger runs = new AtomicInteger();
        CountDownLatch firstRunning = new CountDownLatch(1);
        CountDownLatch letFirstFinish = new CountDownLatch(1);
        ExecutorService pool = Executors.newFixedThreadPool(2);
        try {
            Future<Entry> first = pool.submit(() -> store.getOrStore("k1", "h", () -> {
                runs.incrementAndGet();
                firstRunning.countDown();
                await(letFirstFinish);
                return new Response(201, "{\"winner\":\"first\"}");
            }));
            assertThat(firstRunning.await(20, TimeUnit.SECONDS)).isTrue();
            Future<Entry> second = pool.submit(() -> store.getOrStore("k1", "h", () -> {
                runs.incrementAndGet();
                return new Response(201, "{\"winner\":\"second\"}");
            }));

            Thread.sleep(500);
            assertThat(second.isDone()).as("the second call waits for the first").isFalse();
            letFirstFinish.countDown();

            assertThat(first.get(20, TimeUnit.SECONDS).response().status()).isEqualTo(201);
            assertThat(second.get(20, TimeUnit.SECONDS).response().body()).contains("first");
            assertThat(runs).hasValue(1);
        } finally {
            letFirstFinish.countDown();
            pool.shutdownNow();
        }
    }

    @Test
    void aWaitingCallRunsTheRequestItselfWhenTheFirstOneFails() throws Exception {
        CountDownLatch firstRunning = new CountDownLatch(1);
        CountDownLatch letFirstFail = new CountDownLatch(1);
        ExecutorService pool = Executors.newFixedThreadPool(2);
        try {
            Future<Entry> first = pool.submit(() -> store.getOrStore("k1", "h", () -> {
                firstRunning.countDown();
                await(letFirstFail);
                throw new IllegalStateException("first fails");
            }));
            assertThat(firstRunning.await(20, TimeUnit.SECONDS)).isTrue();
            Future<Entry> second = pool.submit(() -> store.getOrStore("k1", "h", () -> new Response(200, "{}")));

            Thread.sleep(300);
            letFirstFail.countDown();

            assertThatThrownBy(() -> first.get(20, TimeUnit.SECONDS)).hasRootCauseMessage("first fails");
            assertThat(second.get(20, TimeUnit.SECONDS).response().status()).isEqualTo(200);
        } finally {
            letFirstFail.countDown();
            pool.shutdownNow();
        }
    }

    private static void await(CountDownLatch latch) {
        try {
            if (!latch.await(20, TimeUnit.SECONDS)) {
                throw new IllegalStateException("timed out");
            }
        } catch (InterruptedException e) {
            Thread.currentThread().interrupt();
            throw new IllegalStateException(e);
        }
    }
}
