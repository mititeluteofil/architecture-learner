package dev.architecturelearner.loanservicing.loan.adapter.persistence;

import dev.architecturelearner.loanservicing.loan.application.port.out.OutboxStore.OutboxMessage;
import org.junit.jupiter.api.BeforeEach;
import org.junit.jupiter.api.Test;
import org.springframework.jdbc.core.simple.JdbcClient;

import java.sql.Timestamp;
import java.time.Instant;
import java.time.temporal.ChronoUnit;
import java.util.ArrayList;
import java.util.List;
import java.util.UUID;
import java.util.concurrent.CompletableFuture;
import java.util.concurrent.CountDownLatch;
import java.util.concurrent.TimeUnit;

import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

class JdbcOutboxStoreTest {

    private static final Instant T0 = Instant.parse("2024-05-01T10:00:00Z");

    private final JdbcClient jdbc = PostgresSupport.jdbc();
    private final JdbcOutboxStore store = new JdbcOutboxStore(jdbc, PostgresSupport.transaction());

    @BeforeEach
    void emptyOutbox() {
        jdbc.sql("TRUNCATE outbox").update();
    }

    private UUID insert(UUID loan, int second, String type) {
        UUID id = UUID.randomUUID();
        jdbc.sql("""
                INSERT INTO outbox (id, aggregate_type, aggregate_id, event_type, payload, occurred_at)
                VALUES (:id, 'loan', :loan, :type, '{}'::jsonb, :at)
                """).param("id", id).param("loan", loan).param("type", type)
                .param("at", Timestamp.from(T0.plus(second, ChronoUnit.SECONDS))).update();
        return id;
    }

    private boolean published(UUID id) {
        return jdbc.sql("SELECT published_at IS NOT NULL FROM outbox WHERE id = :id").param("id", id)
                .query(Boolean.class).single();
    }

    @Test
    void publishedMessagesAreMarkedAndNotOfferedAgain() {
        UUID loan = UUID.randomUUID();
        UUID first = insert(loan, 1, "a");
        UUID second = insert(loan, 2, "b");

        List<UUID> seen = new ArrayList<>();
        store.relayBatch(100, (messages, outcomes) -> messages.forEach(m -> {
            seen.add(m.id());
            outcomes.published(m.id());
        }));
        assertThat(seen).containsExactly(first, second);
        assertThat(published(first)).isTrue();

        List<UUID> again = new ArrayList<>();
        store.relayBatch(100, (messages, outcomes) -> messages.forEach(m -> again.add(m.id())));
        assertThat(again).isEmpty();
    }

    @Test
    void failuresCountAnAttemptAndStayUnpublished() {
        UUID id = insert(UUID.randomUUID(), 1, "a");
        store.relayBatch(100, (messages, outcomes) -> outcomes.failed(id));
        assertThat(published(id)).isFalse();
        List<Integer> attempts = new ArrayList<>();
        store.relayBatch(100, (messages, outcomes) -> messages.forEach(m -> attempts.add(m.attempts())));
        assertThat(attempts).containsExactly(1);
    }

    @Test
    void aHandlerThatThrowsCommitsNothing() {
        UUID id = insert(UUID.randomUUID(), 1, "a");
        assertThatThrownBy(() -> store.relayBatch(100, (messages, outcomes) -> {
            outcomes.published(id);
            throw new IllegalStateException("crash after send");
        })).isInstanceOf(IllegalStateException.class);
        assertThat(published(id)).isFalse();
    }

    @Test
    void aSecondRelayCannotOvertakeALoanWhoseEarlierMessageIsHeld() throws Exception {
        UUID loanA = UUID.randomUUID();
        UUID loanB = UUID.randomUUID();
        UUID a1 = insert(loanA, 1, "a1");
        UUID a2 = insert(loanA, 3, "a2");
        UUID b1 = insert(loanB, 2, "b1");

        CountDownLatch holding = new CountDownLatch(1);
        CountDownLatch release = new CountDownLatch(1);
        // Relay 1 takes only the oldest row (a1) and keeps it locked.
        CompletableFuture<Void> first = CompletableFuture.runAsync(() -> store.relayBatch(1, (messages, outcomes) -> {
            assertThat(messages).extracting(OutboxMessage::id).containsExactly(a1);
            holding.countDown();
            await(release);
            outcomes.published(a1);
        }));
        assertThat(holding.await(10, TimeUnit.SECONDS)).isTrue();

        // Relay 2 skips the locked a1; a2 must be held back with it, but loan B is free to go.
        List<UUID> offered = new ArrayList<>();
        store.relayBatch(100, (messages, outcomes) -> messages.forEach(m -> offered.add(m.id())));
        assertThat(offered).containsExactly(b1);

        release.countDown();
        first.get(10, TimeUnit.SECONDS);

        List<UUID> later = new ArrayList<>();
        store.relayBatch(100, (messages, outcomes) -> messages.forEach(m -> later.add(m.id())));
        assertThat(later).contains(a2).doesNotContain(a1);
    }

    @Test
    void rowsBeyondTheBatchLimitHoldBackTheirLoansLaterRows() {
        UUID loan = UUID.randomUUID();
        UUID other = UUID.randomUUID();
        UUID first = insert(loan, 1, "first");
        insert(other, 2, "other");
        insert(loan, 3, "third");
        // The batch is {first, other}; "third" has "first" in the batch, so it is simply not selected (limit).
        List<UUID> offered = new ArrayList<>();
        store.relayBatch(2, (messages, outcomes) -> messages.forEach(m -> offered.add(m.id())));
        assertThat(offered).hasSize(2).contains(first);
    }

    @Test
    void deletesOnlyOldPublishedRows() {
        UUID oldPublished = insert(UUID.randomUUID(), 1, "old");
        UUID freshPublished = insert(UUID.randomUUID(), 2, "fresh");
        UUID unpublished = insert(UUID.randomUUID(), 3, "pending");
        jdbc.sql("UPDATE outbox SET published_at = :at WHERE id = :id").param("id", oldPublished)
                .param("at", Timestamp.from(T0.minus(8, ChronoUnit.DAYS))).update();
        jdbc.sql("UPDATE outbox SET published_at = :at WHERE id = :id").param("id", freshPublished)
                .param("at", Timestamp.from(T0.minus(6, ChronoUnit.DAYS))).update();

        int deleted = store.deletePublishedBefore(T0.minus(7, ChronoUnit.DAYS));

        assertThat(deleted).isEqualTo(1);
        List<UUID> left = jdbc.sql("SELECT id FROM outbox").query(UUID.class).list();
        assertThat(left).containsExactlyInAnyOrder(freshPublished, unpublished);
    }

    private static void await(CountDownLatch latch) {
        try {
            latch.await(10, TimeUnit.SECONDS);
        } catch (InterruptedException e) {
            Thread.currentThread().interrupt();
        }
    }
}
