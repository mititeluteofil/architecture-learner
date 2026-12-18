package dev.architecturelearner.loanservicing.loan.adapter.persistence;

import dev.architecturelearner.loanservicing.loan.domain.model.Loan;
import org.junit.jupiter.api.BeforeEach;
import org.junit.jupiter.api.Test;

import java.time.Clock;
import java.time.Instant;
import java.time.temporal.ChronoUnit;
import java.util.ArrayList;
import java.util.List;
import java.util.UUID;

import static dev.architecturelearner.loanservicing.loan.adapter.persistence.PostgresTestSupport.JDBC;
import static dev.architecturelearner.loanservicing.loan.adapter.persistence.PostgresTestSupport.TX;
import static dev.architecturelearner.loanservicing.loan.adapter.persistence.PostgresTestSupport.count;
import static dev.architecturelearner.loanservicing.loan.adapter.persistence.PostgresTestSupport.draftLoan;
import static org.assertj.core.api.Assertions.assertThat;

class JdbcOutboxStoreTest {

    private final JdbcOutboxStore store = new JdbcOutboxStore(JDBC, TX);

    @BeforeEach
    void clean() {
        PostgresTestSupport.emptyTables();
    }

    private UUID insert(Instant occurredAt, Instant publishedAt) {
        UUID id = UUID.randomUUID();
        JDBC.sql("""
                INSERT INTO outbox (id, aggregate_type, aggregate_id, event_type, payload, headers, occurred_at,
                                    published_at)
                VALUES (:id, 'Loan', :agg, 'loan.LoanOriginated.v1', '{"a":1}'::jsonb, '{}'::jsonb, :at, :pub)
                """)
            .param("id", id).param("agg", UUID.randomUUID())
            .param("at", java.sql.Timestamp.from(occurredAt))
            .param("pub", publishedAt == null ? null : java.sql.Timestamp.from(publishedAt))
            .update();
        return id;
    }

    @Test
    void batchIsOldestFirstAndMarksRowsPublished() {
        Instant now = Instant.now();
        UUID newest = insert(now, null);
        UUID oldest = insert(now.minusSeconds(20), null);
        UUID middle = insert(now.minusSeconds(10), null);
        List<UUID> seen = new ArrayList<>();

        int published = store.relayBatch(100, row -> seen.add(row.id()));

        assertThat(published).isEqualTo(3);
        assertThat(seen).containsExactly(oldest, middle, newest);
        assertThat(count("outbox WHERE published_at IS NOT NULL")).isEqualTo(3);
        assertThat(store.relayBatch(100, row -> seen.add(row.id()))).isZero();
    }

    @Test
    void aFailedSendIncrementsAttemptsAndStopsTheBatch() {
        Instant now = Instant.now();
        UUID first = insert(now.minusSeconds(30), null);
        UUID second = insert(now.minusSeconds(20), null);
        UUID third = insert(now.minusSeconds(10), null);

        int published = store.relayBatch(100, row -> {
            if (row.id().equals(second)) {
                throw new IllegalStateException("broker down");
            }
        });

        assertThat(published).isEqualTo(1);
        assertThat(attempts(first)).isZero();
        assertThat(attempts(second)).isEqualTo(1);
        assertThat(attempts(third)).isZero();
        assertThat(isPublished(first)).isTrue();
        assertThat(isPublished(second)).isFalse();
        assertThat(isPublished(third)).isFalse();
    }

    @Test
    void rowsLockedByAnotherRelayAreSkipped() throws Exception {
        UUID locked = insert(Instant.now().minusSeconds(10), null);
        UUID free = insert(Instant.now(), null);
        List<UUID> seenByOther = new ArrayList<>();

        int published = store.relayBatch(1, row -> {
            // While this relay holds the oldest row, a second relay gets the next one instead of waiting.
            seenByOther.addAll(new ArrayList<>(secondRelayRows()));
        });

        assertThat(published).isEqualTo(1);
        assertThat(seenByOther).containsExactly(free).doesNotContain(locked);
    }

    private List<UUID> secondRelayRows() {
        List<UUID> ids = new ArrayList<>();
        var other = new JdbcOutboxStore(JDBC, TX);
        var thread = new Thread(() -> other.relayBatch(100, row -> ids.add(row.id())));
        thread.start();
        try {
            thread.join(10_000);
        } catch (InterruptedException e) {
            Thread.currentThread().interrupt();
        }
        return ids;
    }

    @Test
    void janitorQueryDeletesOnlyOldPublishedRows() {
        Instant now = Instant.now();
        UUID oldPublished = insert(now.minus(10, ChronoUnit.DAYS), now.minus(9, ChronoUnit.DAYS));
        UUID recentPublished = insert(now.minus(2, ChronoUnit.DAYS), now.minus(1, ChronoUnit.DAYS));
        UUID oldUnpublished = insert(now.minus(10, ChronoUnit.DAYS), null);

        int deleted = store.deletePublishedBefore(now.minus(7, ChronoUnit.DAYS));

        assertThat(deleted).isEqualTo(1);
        List<UUID> remaining = JDBC.sql("SELECT id FROM outbox").query(UUID.class).list();
        assertThat(remaining).containsExactlyInAnyOrder(recentPublished, oldUnpublished)
            .doesNotContain(oldPublished);
    }

    @Test
    void relayedRowCarriesTheWrittenEvent() {
        Loan loan = draftLoan();
        new OutboxWriter(JDBC, Clock.systemUTC(), PersistenceFixtures.serializer()).publish(loan.pullEvents());
        List<JdbcOutboxStore.OutboxRow> rows = new ArrayList<>();

        store.relayBatch(10, rows::add);

        assertThat(rows).singleElement().satisfies(row -> {
            assertThat(row.aggregateId()).isEqualTo(loan.id().value());
            assertThat(row.eventType()).isEqualTo("loan.LoanOriginated.v1");
            assertThat(row.payload()).contains(loan.id().toString());
        });
    }

    private int attempts(UUID id) {
        return JDBC.sql("SELECT attempts FROM outbox WHERE id = :id").param("id", id).query(Integer.class).single();
    }

    private boolean isPublished(UUID id) {
        return JDBC.sql("SELECT published_at IS NOT NULL FROM outbox WHERE id = :id").param("id", id)
            .query(Boolean.class).single();
    }
}
