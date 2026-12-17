package dev.architecturelearner.loanservicing.payments.adapter.persistence;

import dev.architecturelearner.loanservicing.payments.application.error.ConcurrentModification;
import dev.architecturelearner.loanservicing.payments.application.port.out.LoanViews;
import dev.architecturelearner.loanservicing.payments.application.port.out.RefundRequests;
import dev.architecturelearner.loanservicing.payments.domain.model.Money;
import dev.architecturelearner.loanservicing.payments.domain.model.Payment;
import dev.architecturelearner.loanservicing.payments.domain.model.RejectionReason;
import dev.architecturelearner.loanservicing.payments.domain.saga.PaymentAllocationSaga;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaInput;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaPolicy;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaState;
import org.junit.jupiter.api.BeforeEach;
import org.junit.jupiter.api.Test;

import java.math.BigDecimal;
import java.time.Duration;
import java.time.Instant;
import java.time.LocalDate;
import java.util.Currency;
import java.util.List;
import java.util.UUID;

import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

/** The payments schema through the JDBC adapters, against a real Postgres. */
class PaymentsPersistenceTest {

    static final Currency EUR = Currency.getInstance("EUR");
    static final SagaPolicy POLICY = new SagaPolicy(Duration.ofMinutes(5), 3);

    private final PostgresFixture db = new PostgresFixture();

    @BeforeEach
    void clean() {
        db.clean();
    }

    static Money eur(String amount) {
        return new Money(new BigDecimal(amount), EUR);
    }

    private Payment newPayment() {
        Payment payment = Payment.receive(UUID.randomUUID(), eur("100.00"), LocalDate.parse("2026-03-01"));
        db.inTx(() -> db.payments.save(payment));
        return payment;
    }

    private PaymentAllocationSaga newSaga(Payment payment) {
        PaymentAllocationSaga saga = PaymentAllocationSaga.start(payment.id().value(), payment.loanId(), payment.amount());
        db.inTx(() -> db.sagas.save(saga));
        return saga;
    }

    private PaymentAllocationSaga reload(PaymentAllocationSaga saga) {
        return db.sagas.findById(saga.id()).orElseThrow();
    }

    @Test
    void aPaymentRoundTrips() {
        Payment payment = newPayment();

        assertThat(db.payments.findById(payment.id().value())).contains(payment);
        assertThat(db.payments.findById(UUID.randomUUID())).isEmpty();
    }

    @Test
    void writesNeedTheSurroundingTransaction() {
        Payment payment = Payment.receive(UUID.randomUUID(), eur("1.00"), LocalDate.parse("2026-03-01"));

        assertThatThrownBy(() -> db.payments.save(payment)).isInstanceOf(IllegalStateException.class)
                .hasMessageContaining("transaction");
        assertThatThrownBy(() -> db.inbox.firstDelivery(UUID.randomUUID())).isInstanceOf(IllegalStateException.class);
        assertThatThrownBy(() -> db.messages.paymentRefunded(payment, eur("1.00"), RejectionReason.NOT_FOUND))
                .isInstanceOf(IllegalStateException.class);
    }

    @Test
    void aSagaRoundTripsThroughEveryState() {
        Payment payment = newPayment();
        PaymentAllocationSaga saga = newSaga(payment);
        assertThat(reload(saga).state()).isEqualTo(new SagaState.Received());
        assertThat(reload(saga).version()).isEqualTo(1);

        UUID command = UUID.randomUUID();
        Instant now = Instant.parse("2026-03-01T10:00:00Z");
        saga = reload(saga);
        saga.handle(new SagaInput.Start(command), now, POLICY);
        PaymentAllocationSaga started = saga;
        db.inTx(() -> db.sagas.save(started));
        assertThat(reload(saga).state()).isEqualTo(new SagaState.AwaitingLoan(command, 1, now.plus(Duration.ofMinutes(5))));
        assertThat(reload(saga).version()).isEqualTo(2);

        saga = reload(saga);
        saga.handle(new SagaInput.LoanApplied(command, eur("80.00"), eur("20.00")), now, POLICY);
        PaymentAllocationSaga pending = saga;
        db.inTx(() -> db.sagas.save(pending));
        assertThat(reload(saga).state()).isEqualTo(new SagaState.RefundPending(PaymentAllocationSaga.refundIdOf(saga.id()),
                eur("20.00"), eur("80.00"), null));

        saga = reload(saga);
        saga.handle(new SagaInput.RefundIssued(PaymentAllocationSaga.refundIdOf(saga.id())), now, POLICY);
        PaymentAllocationSaga done = saga;
        db.inTx(() -> db.sagas.save(done));
        assertThat(reload(saga).state()).isEqualTo(new SagaState.Completed(eur("80.00"), eur("20.00")));
        assertThat(db.sagas.findByPaymentId(payment.id().value())).isPresent();
        assertThat(reload(saga).amount()).isEqualTo(eur("100.00"));
        assertThat(reload(saga).loanId()).isEqualTo(payment.loanId());
    }

    @Test
    void theOtherEndStatesRoundTrip() {
        for (SagaState end : List.<SagaState>of(
                new SagaState.Refunded(eur("100.00"), RejectionReason.CURRENCY_MISMATCH),
                new SagaState.Failed("no reply"),
                new SagaState.Applied(eur("100.00"), eur("0.00")))) {
            db.clean();
            Payment payment = newPayment();
            PaymentAllocationSaga saga = PaymentAllocationSaga.reconstitute(UUID.randomUUID(), payment.id().value(),
                    payment.loanId(), payment.amount(), end, 0);
            db.inTx(() -> db.sagas.save(saga));

            assertThat(reload(saga).state()).isEqualTo(end);
        }
    }

    @Test
    void savingWithAStaleVersionIsAConcurrentModificationAndWritesNothing() {
        PaymentAllocationSaga first = newSaga(newPayment());
        PaymentAllocationSaga a = reload(first);
        PaymentAllocationSaga b = reload(first);
        // Postgres keeps microseconds, so the test's instants have no finer part.
        Instant now = Instant.now().truncatedTo(java.time.temporal.ChronoUnit.MICROS);
        a.handle(new SagaInput.Start(UUID.randomUUID()), now, POLICY);
        b.handle(new SagaInput.Start(UUID.randomUUID()), now, POLICY);
        db.inTx(() -> db.sagas.save(a));

        assertThatThrownBy(() -> db.inTx(() -> db.sagas.save(b))).isInstanceOf(ConcurrentModification.class);

        assertThat(reload(first).state()).isEqualTo(a.state());
        assertThat(reload(first).version()).isEqualTo(2);
    }

    @Test
    void lockTimedOutReturnsOnlyAwaitingSagasPastTheirDeadlineAndSkipsLockedOnes() throws Exception {
        Instant now = Instant.parse("2026-03-01T10:10:00Z");
        PaymentAllocationSaga overdue = startedSaga(now.minusSeconds(60));
        startedSaga(now.plusSeconds(60));
        newSaga(newPayment());

        List<PaymentAllocationSaga> locked = db.inTx(() -> db.sagas.lockTimedOut(now, 10));
        assertThat(locked).extracting(PaymentAllocationSaga::id).containsExactly(overdue.id());

        // A second sweeper does not see what the first holds.
        var pool = java.util.concurrent.Executors.newSingleThreadExecutor();
        try {
            db.inTx(() -> {
                assertThat(db.sagas.lockTimedOut(now, 10)).hasSize(1);
                var other = pool.submit(() -> db.inTx(() -> db.sagas.lockTimedOut(now, 10)));
                try {
                    assertThat(other.get(20, java.util.concurrent.TimeUnit.SECONDS)).isEmpty();
                } catch (Exception e) {
                    throw new IllegalStateException(e);
                }
            });
        } finally {
            pool.shutdownNow();
        }
    }

    /** A saga in AwaitingLoan whose deadline is {@code deadline}. */
    private PaymentAllocationSaga startedSaga(Instant deadline) {
        Payment payment = newPayment();
        PaymentAllocationSaga saga = PaymentAllocationSaga.reconstitute(UUID.randomUUID(), payment.id().value(),
                payment.loanId(), payment.amount(), new SagaState.AwaitingLoan(UUID.randomUUID(), 1, deadline), 0);
        db.inTx(() -> db.sagas.save(saga));
        return saga;
    }

    @Test
    void refundsAreQueuedOnceIssuedOnceAndFailuresAreCounted() {
        Payment payment = newPayment();
        PaymentAllocationSaga saga = newSaga(payment);
        UUID refundId = PaymentAllocationSaga.refundIdOf(saga.id());

        db.inTx(() -> {
            db.refunds.request(refundId, payment.id().value(), saga.id(), eur("20.00"));
            db.refunds.request(refundId, payment.id().value(), saga.id(), eur("20.00"));
        });
        assertThat(db.count("refunds")).isEqualTo(1);

        List<RefundRequests.Refund> queued = db.inTx(() -> db.refunds.lockRequested(10));
        assertThat(queued).singleElement().satisfies(r -> {
            assertThat(r.amount()).isEqualTo(eur("20.00"));
            assertThat(r.attempts()).isZero();
        });

        db.inTx(() -> db.refunds.recordFailure(refundId));
        assertThat(db.inTx(() -> db.refunds.lockRequested(10))).singleElement()
                .satisfies(r -> assertThat(r.attempts()).isEqualTo(1));

        db.inTx(() -> db.refunds.markIssued(refundId));
        assertThat(db.inTx(() -> db.refunds.lockRequested(10))).isEmpty();
        assertThat(db.jdbc.sql("SELECT status FROM refunds").query(String.class).single()).isEqualTo("ISSUED");
        assertThat(db.jdbc.sql("SELECT issued_at IS NOT NULL FROM refunds").query(Boolean.class).single()).isTrue();
    }

    @Test
    void theInboxAcceptsAMessageOnceAndRollsBackWithTheWork() {
        UUID id = UUID.randomUUID();

        assertThat(db.inTx(() -> db.inbox.firstDelivery(id))).isTrue();
        assertThat(db.inTx(() -> db.inbox.firstDelivery(id))).isFalse();

        UUID rolledBack = UUID.randomUUID();
        assertThatThrownBy(() -> db.inTx(() -> {
            db.inbox.firstDelivery(rolledBack);
            throw new IllegalStateException("work failed");
        })).isInstanceOf(IllegalStateException.class);
        assertThat(db.inTx(() -> db.inbox.firstDelivery(rolledBack))).as("not remembered after the rollback").isTrue();
    }

    @Test
    void theLoanViewUpsertsAndKeepsTheKnownCurrency() {
        UUID loan = UUID.randomUUID();

        db.inTx(() -> db.loanViews.upsert(loan, "DRAFT", EUR));
        db.inTx(() -> db.loanViews.upsert(loan, "ACTIVE", null));

        assertThat(db.loanViews.find(loan)).contains(new LoanViews.LoanView(loan, EUR, "ACTIVE"));
        assertThat(db.loanViews.find(UUID.randomUUID())).isEmpty();
    }

    @Test
    void theIdempotencyStoreReplaysTheFirstResponseAndForgetsFailures() {
        var store = db.idempotencyStore(db.clock);
        int[] runs = {0};

        var first = store.getOrStore("k", "h", () -> {
            runs[0]++;
            return new dev.architecturelearner.loanservicing.payments.application.port.out.IdempotencyStore.Response(202, "{\"a\":1}");
        });
        var second = store.getOrStore("k", "h", () -> {
            runs[0]++;
            return new dev.architecturelearner.loanservicing.payments.application.port.out.IdempotencyStore.Response(202, "{\"a\":2}");
        });

        // jsonb normalizes whitespace, so compare the replayed body ignoring it.
        assertThat(second.requestHash()).isEqualTo(first.requestHash());
        assertThat(second.response().status()).isEqualTo(202);
        assertThat(second.response().body()).isEqualToIgnoringWhitespace("{\"a\":1}");
        assertThat(runs[0]).isEqualTo(1);
        assertThatThrownBy(() -> store.getOrStore("bad", "h", () -> {
            throw new IllegalStateException("boom");
        })).isInstanceOf(IllegalStateException.class);
        assertThat(db.count("idempotency_keys")).isEqualTo(1);
    }

    @Test
    void theRelayViewReturnsTopicKeyAndKeepsPerAggregateOrder() {
        Payment payment = newPayment();
        db.inTx(() -> {
            db.messages.applyPaymentToLoan(UUID.randomUUID(), UUID.randomUUID(), payment);
            db.messages.paymentCompleted(payment, eur("100.00"), eur("0.00"));
        });

        List<JdbcOutbox.Row> rows = db.inTx(() -> db.outbox.lockBatch(10));

        assertThat(rows).extracting(JdbcOutbox.Row::eventType)
                .containsExactly("loan.ApplyPaymentToLoan.v1", "payment.PaymentCompleted.v1");
        assertThat(rows).extracting(JdbcOutbox.Row::topic).containsExactly("loan.commands.v1", "payment.events.v1");
        assertThat(rows).extracting(JdbcOutbox.Row::key).containsOnly(payment.loanId().toString());

        db.inTx(() -> db.outbox.markPublished(rows.get(0).id()));
        db.inTx(() -> db.outbox.recordFailure(rows.get(1).id()));
        assertThat(db.inTx(() -> db.outbox.lockBatch(10))).extracting(JdbcOutbox.Row::eventType)
                .containsExactly("payment.PaymentCompleted.v1");
        assertThat(db.outbox.deletePublishedBefore(Instant.now().plusSeconds(60))).isEqualTo(1);
    }
}
