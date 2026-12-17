package dev.architecturelearner.loanservicing.payments.adapter.persistence;

import dev.architecturelearner.loanservicing.payments.application.error.ConcurrentModification;
import dev.architecturelearner.loanservicing.payments.domain.model.LoanId;
import dev.architecturelearner.loanservicing.payments.domain.model.Money;
import dev.architecturelearner.loanservicing.payments.domain.model.Payment;
import dev.architecturelearner.loanservicing.payments.domain.model.PaymentId;
import dev.architecturelearner.loanservicing.payments.domain.model.Refund;
import dev.architecturelearner.loanservicing.payments.domain.model.RefundReason;
import dev.architecturelearner.loanservicing.payments.domain.model.RejectionReason;
import dev.architecturelearner.loanservicing.payments.domain.model.Saga;
import dev.architecturelearner.loanservicing.payments.domain.model.SagaId;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaState;
import dev.architecturelearner.loanservicing.payments.domain.saga.Step;
import org.junit.jupiter.api.BeforeEach;
import org.junit.jupiter.api.Test;
import org.springframework.jdbc.core.simple.JdbcClient;

import java.math.BigDecimal;
import java.time.Clock;
import java.time.Instant;
import java.time.LocalDate;
import java.util.Currency;
import java.util.List;
import java.util.UUID;
import java.util.concurrent.CountDownLatch;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import java.util.concurrent.Future;
import java.util.concurrent.atomic.AtomicInteger;

import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

/** The JDBC adapters against a real Postgres 16 migrated with the real files (ADR-0018). */
class PaymentsPersistenceTest {

    private static final Currency EUR = Currency.getInstance("EUR");
    private static final Instant NOW = Instant.parse("2030-01-10T10:00:00Z");

    private final JdbcClient jdbc = PostgresSupport.jdbc();
    private final Clock clock = Clock.fixed(NOW, java.time.ZoneOffset.UTC);
    private final JdbcPaymentRepository payments = new JdbcPaymentRepository(jdbc, clock);
    private final JdbcSagaRepository sagas = new JdbcSagaRepository(jdbc);
    private final JdbcRefundRepository refunds = new JdbcRefundRepository(jdbc, clock);

    @BeforeEach
    void clean() {
        jdbc.sql("DELETE FROM refunds").update();
        jdbc.sql("DELETE FROM payment_sagas").update();
        jdbc.sql("DELETE FROM payments").update();
        jdbc.sql("DELETE FROM loan_view").update();
        jdbc.sql("DELETE FROM inbox").update();
    }

    private static Money eur(String amount) {
        return new Money(new BigDecimal(amount), EUR);
    }

    private Payment newPayment() {
        Payment payment = Payment.receive(PaymentId.newId(), new LoanId(UUID.randomUUID()), eur("100.00"),
                LocalDate.of(2030, 1, 10));
        payments.save(payment);
        return payment;
    }

    // ---- payments ----

    @Test
    void aPaymentRoundTripsAndKeepsWhatTheLoanReplied() {
        Payment payment = newPayment();
        assertThat(payments.findById(payment.id())).contains(payment);

        Payment applied = payment.withApplication(eur("80.00"), eur("20.00"));
        payments.save(applied);
        assertThat(payments.findById(payment.id())).contains(applied);

        Payment rejected = payment.withRejection(RejectionReason.NOT_FOUND);
        payments.save(rejected);
        assertThat(payments.findById(payment.id())).contains(rejected);
        assertThat(payments.findById(PaymentId.newId())).isEmpty();
    }

    // ---- sagas ----

    @Test
    void aSagaRoundTripsThroughExactlyTheColumnsOfAdr0023() {
        Payment payment = newPayment();
        Saga saga = new Saga(SagaId.newId(), payment.id(), new SagaState.AwaitingLoan(2), NOW.plusSeconds(300), 0);
        sagas.insert(saga);

        assertThat(sagas.findByPaymentId(payment.id())).contains(saga);
        assertThat(sagas.lockById(saga.id())).contains(saga);
        List<String> columns = jdbc.sql("""
                SELECT column_name FROM information_schema.columns WHERE table_name = 'payment_sagas'
                ORDER BY ordinal_position
                """).query(String.class).list();
        assertThat(columns).containsExactly("id", "payment_id", "state", "step", "attempts", "deadline", "version");
        assertThat(jdbc.sql("SELECT state || '/' || step || '/' || attempts FROM payment_sagas").query(String.class)
                .single()).isEqualTo("AWAITING_LOAN/APPLY_TO_LOAN/2");
    }

    @Test
    void anUpdateBumpsTheVersionAndAStaleUpdateIsAConcurrentModification() {
        Payment payment = newPayment();
        Saga saga = Saga.start(SagaId.newId(), payment.id());
        sagas.insert(saga);

        sagas.update(saga.moveTo(new SagaState.AwaitingLoan(0), NOW.plusSeconds(300)));

        Saga stored = sagas.lockById(saga.id()).orElseThrow();
        assertThat(stored.version()).isEqualTo(1);
        assertThat(stored.state()).isEqualTo(new SagaState.AwaitingLoan(0));
        assertThatThrownBy(() -> sagas.update(saga.moveTo(new SagaState.Completed(), null)))
                .isInstanceOf(ConcurrentModification.class);
        assertThat(sagas.lockById(saga.id()).orElseThrow().state()).isEqualTo(new SagaState.AwaitingLoan(0));
    }

    @Test
    void theTransientAppliedStateIsNeverStored() {
        Payment payment = newPayment();
        Saga saga = Saga.start(SagaId.newId(), payment.id());

        assertThatThrownBy(() -> sagas.insert(saga.moveTo(new SagaState.Applied(eur("1.00"), eur("0.00")), null)))
                .isInstanceOf(IllegalStateException.class);
    }

    @Test
    void theSweeperFindsOnlyDueSagasInTheRightState() {
        Saga overdue = insert(new SagaState.AwaitingLoan(0), NOW.minusSeconds(1));
        insert(new SagaState.AwaitingLoan(0), NOW.plusSeconds(60));
        Saga refundDue = insert(new SagaState.RefundPending(RefundReason.EXCESS, 1), NOW);
        insert(new SagaState.Completed(), null);
        insert(new SagaState.Failed(Step.APPLY_TO_LOAN), null);

        assertThat(sagas.findDueAwaitingLoan(NOW, 10)).containsExactly(overdue.id());
        assertThat(sagas.findDueRefunds(NOW, 10)).containsExactly(refundDue.id());
    }

    private Saga insert(SagaState state, Instant deadline) {
        Saga saga = new Saga(SagaId.newId(), newPayment().id(), state, deadline, 0);
        sagas.insert(saga);
        return saga;
    }

    @Test
    void twoTransactionsOnOneSagaTakeTurns() throws Exception {
        Saga saga = insert(new SagaState.AwaitingLoan(0), NOW);
        var tx = PostgresSupport.transaction();
        CountDownLatch holding = new CountDownLatch(1);
        CountDownLatch release = new CountDownLatch(1);
        AtomicInteger order = new AtomicInteger();
        ExecutorService pool = Executors.newFixedThreadPool(2);
        try {
            Future<Integer> first = pool.submit(() -> tx.execute(status -> {
                sagas.lockById(saga.id());
                holding.countDown();
                try {
                    release.await();
                } catch (InterruptedException e) {
                    Thread.currentThread().interrupt();
                }
                return order.incrementAndGet();
            }));
            holding.await();
            Future<Integer> second = pool.submit(() -> tx.execute(status -> {
                sagas.lockById(saga.id());
                return order.incrementAndGet();
            }));
            Thread.sleep(300);
            assertThat(second).isNotDone();
            release.countDown();
            assertThat(first.get()).isEqualTo(1);
            assertThat(second.get()).isEqualTo(2);
        } finally {
            pool.shutdownNow();
        }
    }

    // ---- refunds ----

    @Test
    void aRefundRoundTripsAndOnePaymentHasOneRefund() {
        Payment payment = newPayment();
        Refund refund = Refund.request(payment.id(), eur("20.00"), RefundReason.EXCESS);
        refunds.save(refund);
        assertThat(refunds.findByPayment(payment.id())).contains(refund);

        refunds.save(refund.failed(false));
        assertThat(refunds.findByPayment(payment.id()).orElseThrow()).extracting(Refund::status, Refund::attempts)
                .containsExactly(Refund.Status.PENDING, 1);

        assertThatThrownBy(() -> refunds.save(Refund.request(payment.id(), eur("1.00"), RefundReason.EXCESS)))
                .isInstanceOf(org.springframework.dao.DuplicateKeyException.class);
    }

    // ---- inbox ----

    @Test
    void theInboxAnswersTrueOnlyTheFirstTime() {
        JdbcInbox inbox = new JdbcInbox(jdbc, clock);
        UUID id = UUID.randomUUID();

        assertThat(inbox.firstTime(id)).isTrue();
        assertThat(inbox.firstTime(id)).isFalse();
        assertThat(inbox.firstTime(UUID.randomUUID())).isTrue();
    }

    @Test
    void aRolledBackInboxRowDoesNotCountAsHandled() {
        JdbcInbox inbox = new JdbcInbox(jdbc, clock);
        UUID id = UUID.randomUUID();

        PostgresSupport.transaction().executeWithoutResult(status -> {
            assertThat(inbox.firstTime(id)).isTrue();
            status.setRollbackOnly();
        });

        assertThat(inbox.firstTime(id)).isTrue();
    }

    // ---- loan_view ----

    @Test
    void loanViewCachesCurrencyAndStateAndIgnoresLoansItNeverSawOriginated() {
        JdbcLoanViews views = new JdbcLoanViews(jdbc, clock);
        LoanId loan = new LoanId(UUID.randomUUID());

        assertThat(views.upsert(loan, null, "ACTIVE")).isFalse();
        assertThat(views.find(loan)).isEmpty();
        assertThat(views.upsert(loan, EUR, "DRAFT")).isTrue();
        assertThat(views.upsert(loan, null, "ACTIVE")).isTrue();

        assertThat(views.find(loan)).contains(new dev.architecturelearner.loanservicing.payments.application.port.out.LoanViews.LoanView(loan, EUR, "ACTIVE"));
    }

}
