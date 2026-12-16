package dev.architecturelearner.loanservicing.loan.adapter.persistence;

import dev.architecturelearner.loanservicing.loan.domain.event.LoanActivated;
import dev.architecturelearner.loanservicing.loan.domain.event.LoanEvent;
import dev.architecturelearner.loanservicing.loan.domain.event.LoanOriginated;
import dev.architecturelearner.loanservicing.loan.domain.event.PaymentApplied;
import dev.architecturelearner.loanservicing.loan.domain.model.Loan;
import dev.architecturelearner.loanservicing.loan.domain.model.LoanId;
import org.junit.jupiter.api.BeforeEach;
import org.junit.jupiter.api.Test;

import java.time.Instant;
import java.time.LocalDate;
import java.util.List;
import java.util.UUID;
import java.util.concurrent.CountDownLatch;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import java.util.concurrent.Future;
import java.util.concurrent.TimeUnit;

import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

/** {@link OutboxWriter} (the rows) and {@link JdbcOutbox} (locking, order, bookkeeping). */
class OutboxTest {

    private final PostgresFixture db = new PostgresFixture();

    @BeforeEach
    void clean() {
        db.clean();
    }

    private void write(LoanEvent... events) {
        db.inTx(() -> db.outboxWriter.publish(List.of(events)));
    }

    private static LoanEvent originated(LoanId id) {
        Loan loan = Loans.draft();
        return new LoanOriginated(id, loan.borrower(), loan.principal(), loan.rate(), loan.term());
    }

    private static LoanEvent activated(LoanId id) {
        return new LoanActivated(id, LocalDate.of(2025, 1, 10));
    }

    @Test
    void eventsBecomeOrderedRowsWithTheirTypeAndData() {
        LoanId id = LoanId.newId();
        write(originated(id), activated(id));

        List<JdbcOutbox.Row> rows = db.inTx(() -> db.outbox.lockBatch(10));
        assertThat(rows).extracting(JdbcOutbox.Row::eventType)
                .containsExactly("loan.LoanOriginated.v1", "loan.LoanActivated.v1");
        assertThat(rows).extracting(JdbcOutbox.Row::aggregateId).containsOnly(id.value());
        assertThat(rows).extracting(JdbcOutbox.Row::aggregateType).containsOnly("Loan");
        assertThat(rows.get(1).payload()).contains(id.value().toString()).contains("2025-01-10");
        assertThat(rows.get(0).headers()).isEqualTo("{}");
        assertThat(rows.get(0).occurredAt()).isBefore(rows.get(1).occurredAt());
    }

    @Test
    void eventsWrittenInOneTransactionKeepDistinctOccurrenceTimes() {
        LoanId id = LoanId.newId();
        LoanEvent first = new PaymentApplied(id, Loans.paymentId(), Loans.eur("1.00"), Loans.eur("0.00"),
                LocalDate.of(2025, 2, 1));
        LoanEvent second = activated(id);
        write(first, second, first, second);

        List<Instant> times = db.jdbc.sql("SELECT occurred_at FROM outbox ORDER BY occurred_at, id")
                .query((rs, n) -> rs.getTimestamp("occurred_at").toInstant()).list();
        assertThat(times).doesNotHaveDuplicates();
    }

    @Test
    void writingOutsideATransactionIsRefused() {
        LoanId id = LoanId.newId();
        assertThatThrownBy(() -> db.outboxWriter.publish(List.of(activated(id))))
                .isInstanceOf(IllegalStateException.class);
        assertThat(db.count("outbox")).isZero();
    }

    @Test
    void aRolledBackTransactionLeavesNoRows() {
        LoanId id = LoanId.newId();
        assertThatThrownBy(() -> db.inTx(() -> {
            db.outboxWriter.publish(List.of(activated(id)));
            throw new IllegalStateException("boom");
        })).hasMessage("boom");
        assertThat(db.count("outbox")).isZero();
    }

    @Test
    void aSingleRelayGetsEveryRowOldestFirst() {
        LoanId x = LoanId.newId();
        LoanId y = LoanId.newId();
        write(originated(x));
        write(originated(y));
        write(activated(x));

        List<JdbcOutbox.Row> rows = db.inTx(() -> db.outbox.lockBatch(100));

        assertThat(rows).extracting(JdbcOutbox.Row::aggregateId).containsExactly(x.value(), y.value(), x.value());
    }

    @Test
    void theLimitCapsTheBatch() {
        LoanId x = LoanId.newId();
        write(originated(x), activated(x));
        assertThat(db.inTx(() -> db.outbox.lockBatch(1))).hasSize(1);
    }

    @Test
    void aSecondSessionSkipsLockedRowsAndHoldsBackTheLaterEventsOfTheSameLoan() throws Exception {
        LoanId x = LoanId.newId();
        LoanId y = LoanId.newId();
        write(originated(x));
        write(originated(y));
        write(activated(x));
        // Order: x1, y1, x2.

        CountDownLatch locked = new CountDownLatch(1);
        CountDownLatch release = new CountDownLatch(1);
        ExecutorService pool = Executors.newSingleThreadExecutor();
        try {
            Future<List<JdbcOutbox.Row>> first = pool.submit(() -> db.tx.execute(status -> {
                List<JdbcOutbox.Row> rows = db.outbox.lockBatch(1);
                locked.countDown();
                await(release);
                return rows;
            }));
            assertThat(locked.await(20, TimeUnit.SECONDS)).isTrue();

            List<JdbcOutbox.Row> second = db.inTx(() -> db.outbox.lockBatch(100));

            release.countDown();
            List<JdbcOutbox.Row> firstRows = first.get(20, TimeUnit.SECONDS);
            assertThat(firstRows).extracting(JdbcOutbox.Row::eventType).containsExactly("loan.LoanOriginated.v1");
            assertThat(firstRows.get(0).aggregateId()).isEqualTo(x.value());
            // x1 is locked by the first session, so x2 must wait for it; y1 does not depend on it.
            assertThat(second).extracting(JdbcOutbox.Row::aggregateId).containsExactly(y.value());
        } finally {
            release.countDown();
            pool.shutdownNow();
        }
    }

    @Test
    void publishedRowsAreNotSelectedAgainAndFailuresAreCounted() {
        LoanId x = LoanId.newId();
        write(originated(x), activated(x));
        List<JdbcOutbox.Row> rows = db.inTx(() -> db.outbox.lockBatch(10));

        db.inTx(() -> {
            db.outbox.markPublished(rows.get(0).id());
            db.outbox.recordFailure(rows.get(1).id());
            db.outbox.recordFailure(rows.get(1).id());
        });

        List<JdbcOutbox.Row> remaining = db.inTx(() -> db.outbox.lockBatch(10));
        assertThat(remaining).extracting(JdbcOutbox.Row::id).containsExactly(rows.get(1).id());
        assertThat(db.jdbc.sql("SELECT attempts FROM outbox WHERE id = :id").param("id", rows.get(1).id())
                .query(Integer.class).single()).isEqualTo(2);
        assertThat(db.jdbc.sql("SELECT published_at IS NOT NULL FROM outbox WHERE id = :id")
                .param("id", rows.get(0).id()).query(Boolean.class).single()).isTrue();
    }

    @Test
    void aRolledBackBatchLeavesRowsUnpublished() {
        LoanId x = LoanId.newId();
        write(originated(x));
        UUID id = db.inTx(() -> db.outbox.lockBatch(10)).get(0).id();

        assertThatThrownBy(() -> db.inTx(() -> {
            db.outbox.markPublished(id);
            throw new IllegalStateException("crash before commit");
        })).isInstanceOf(IllegalStateException.class);

        assertThat(db.inTx(() -> db.outbox.lockBatch(10))).hasSize(1);
    }

    @Test
    void deletingRemovesOnlyOldPublishedRows() {
        LoanId x = LoanId.newId();
        write(originated(x), activated(x));
        List<JdbcOutbox.Row> rows = db.inTx(() -> db.outbox.lockBatch(10));
        db.jdbc.sql("UPDATE outbox SET published_at = now() - interval '8 days' WHERE id = :id")
                .param("id", rows.get(0).id()).update();
        write(activated(LoanId.newId()));
        db.jdbc.sql("UPDATE outbox SET published_at = now() WHERE id = :id").param("id", rows.get(1).id()).update();

        int deleted = db.outbox.deletePublishedBefore(Instant.now().minusSeconds(7 * 24 * 3600));

        assertThat(deleted).isEqualTo(1);
        assertThat(db.count("outbox")).isEqualTo(2);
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
