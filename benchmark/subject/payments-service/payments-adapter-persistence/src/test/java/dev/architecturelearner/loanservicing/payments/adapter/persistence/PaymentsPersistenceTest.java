package dev.architecturelearner.loanservicing.payments.adapter.persistence;

import dev.architecturelearner.loanservicing.payments.application.port.out.SagaMessages;
import dev.architecturelearner.loanservicing.payments.domain.error.DuplicateIdempotencyKey;
import dev.architecturelearner.loanservicing.payments.domain.error.SagaConcurrentModification;
import dev.architecturelearner.loanservicing.payments.domain.event.PaymentCompleted;
import dev.architecturelearner.loanservicing.payments.domain.event.PaymentEvent;
import dev.architecturelearner.loanservicing.payments.domain.model.LoanId;
import dev.architecturelearner.loanservicing.payments.domain.model.Money;
import dev.architecturelearner.loanservicing.payments.domain.model.Payment;
import dev.architecturelearner.loanservicing.payments.domain.model.PaymentId;
import dev.architecturelearner.loanservicing.payments.domain.model.Refund;
import dev.architecturelearner.loanservicing.payments.domain.model.RefundCause;
import dev.architecturelearner.loanservicing.payments.domain.model.RefundStatus;
import dev.architecturelearner.loanservicing.payments.domain.model.RejectionReason;
import dev.architecturelearner.loanservicing.payments.domain.saga.PaymentAllocationSaga;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaInput;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaPolicy;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaState;
import org.junit.jupiter.api.BeforeEach;
import org.junit.jupiter.api.Test;

import java.math.BigDecimal;
import java.time.Clock;
import java.time.Duration;
import java.time.Instant;
import java.time.LocalDate;
import java.time.ZoneOffset;
import java.time.temporal.ChronoUnit;
import java.util.ArrayList;
import java.util.Currency;
import java.util.List;
import java.util.UUID;

import static dev.architecturelearner.loanservicing.payments.adapter.persistence.PostgresTestSupport.JDBC;
import static dev.architecturelearner.loanservicing.payments.adapter.persistence.PostgresTestSupport.TX;
import static dev.architecturelearner.loanservicing.payments.adapter.persistence.PostgresTestSupport.count;
import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

class PaymentsPersistenceTest {

    private static final Currency EUR = Currency.getInstance("EUR");
    private static final Instant NOW = Instant.parse("2030-01-15T10:00:00Z").truncatedTo(ChronoUnit.MICROS);
    private static final Clock CLOCK = Clock.fixed(NOW, ZoneOffset.UTC);
    private static final SagaPolicy POLICY = new SagaPolicy(Duration.ofMinutes(5), 3);

    private final JdbcPaymentRepository payments = new JdbcPaymentRepository(JDBC);
    private final JdbcSagaRepository sagas = new JdbcSagaRepository(JDBC, CLOCK);
    private final JdbcRefundRepository refunds = new JdbcRefundRepository(JDBC);
    private final JdbcLoanViewRepository views = new JdbcLoanViewRepository(JDBC);
    private final JdbcInbox inbox = new JdbcInbox(JDBC, CLOCK);
    private final JdbcOutbox outbox = new JdbcOutbox(JDBC, TX);

    @BeforeEach
    void clean() {
        PostgresTestSupport.emptyTables();
    }

    private static Money eur(String amount) {
        return new Money(new BigDecimal(amount), EUR);
    }

    private Payment storedPayment(String key) {
        Payment payment = new Payment(PaymentId.newId(), new LoanId(UUID.randomUUID()), eur("150.50"),
            LocalDate.parse("2030-01-15"), key, "hash-" + key, NOW);
        payments.insert(payment);
        return payment;
    }

    private PaymentAllocationSaga storedSaga(Payment payment) {
        PaymentAllocationSaga saga = PaymentAllocationSaga.begin(payment.id(), payment.loanId(), payment.amount());
        sagas.insert(saga);
        return saga;
    }

    // ---- payments ------------------------------------------------------------------------------------------

    @Test
    void aPaymentRoundTripsAndItsKeyIsUnique() {
        Payment payment = storedPayment("key-1");

        assertThat(payments.findById(payment.id())).contains(payment);
        assertThat(payments.findByIdempotencyKey("key-1")).contains(payment);
        assertThat(payments.findByIdempotencyKey("other")).isEmpty();
        assertThatThrownBy(() -> payments.insert(new Payment(PaymentId.newId(), payment.loanId(), eur("1"),
            LocalDate.parse("2030-01-15"), "key-1", "x", NOW))).isInstanceOf(DuplicateIdempotencyKey.class);
    }

    // ---- sagas ---------------------------------------------------------------------------------------------

    @Test
    void aSagaRoundTripsInEveryStateWithItsAmounts() {
        Payment payment = storedPayment("key-1");
        PaymentAllocationSaga saga = storedSaga(payment);
        assertThat(sagas.findById(saga.id())).contains(saga);
        assertThat(sagas.findByPaymentId(payment.id())).contains(saga);

        PaymentAllocationSaga awaiting = saga.handle(new SagaInput.Start(NOW), POLICY).saga();
        sagas.update(awaiting);
        PaymentAllocationSaga stored = sagas.findById(saga.id()).orElseThrow();
        assertThat(stored.state()).isEqualTo(new SagaState.AwaitingLoan());
        assertThat(stored.version()).isEqualTo(1);
        assertThat(stored.deadline()).isEqualTo(NOW.plus(POLICY.timeout()));

        PaymentAllocationSaga refunding = stored.handle(
            new SagaInput.LoanApplied(saga.commandId(), eur("100.50"), eur("50")), POLICY).saga();
        sagas.update(refunding);
        PaymentAllocationSaga withExcess = sagas.findById(saga.id()).orElseThrow();
        assertThat(withExcess.state()).isEqualTo(new SagaState.RefundPending(RefundCause.EXCESS));
        assertThat(withExcess.applied()).isEqualTo(eur("100.5"));
        assertThat(withExcess.excess()).isEqualTo(eur("50"));
        assertThat(withExcess.deadline()).isNull();
        assertThat(withExcess.version()).isEqualTo(2);
    }

    @Test
    void aRejectionAndAFailureAreStoredWithTheirReasons() {
        Payment rejectedPayment = storedPayment("key-1");
        PaymentAllocationSaga rejected = storedSaga(rejectedPayment).handle(new SagaInput.Start(NOW), POLICY).saga();
        PaymentAllocationSaga refused = rejected.handle(
            new SagaInput.LoanRejected(rejected.commandId(), RejectionReason.NOT_FOUND), POLICY).saga();
        sagas.update(rejected);
        sagas.update(refused.withVersion(1));
        assertThat(sagas.findById(refused.id())).hasValueSatisfying(saga -> {
            assertThat(saga.state()).isEqualTo(new SagaState.RefundPending(RefundCause.REJECTED));
            assertThat(saga.rejection()).isEqualTo(RejectionReason.NOT_FOUND);
        });

        Payment failedPayment = storedPayment("key-2");
        PaymentAllocationSaga saga = storedSaga(failedPayment).handle(new SagaInput.Start(NOW), POLICY).saga();
        sagas.update(saga);
        Instant now = NOW;
        saga = saga.withVersion(1);
        for (int i = 0; i <= POLICY.maxResends(); i++) {
            now = now.plus(POLICY.timeout());
            saga = saga.handle(new SagaInput.TimerFired(now), POLICY).saga();
            sagas.update(saga);
            saga = saga.withVersion(saga.version() + 1);
        }
        assertThat(sagas.findById(saga.id())).hasValueSatisfying(stored -> {
            assertThat(stored.state()).isEqualTo(new SagaState.Failed());
            assertThat(stored.failure()).contains("3 resend");
            assertThat(stored.attempts()).isEqualTo(3);
        });
    }

    @Test
    void aStaleSagaUpdateIsRefused() {
        PaymentAllocationSaga saga = storedSaga(storedPayment("key-1"));
        PaymentAllocationSaga started = saga.handle(new SagaInput.Start(NOW), POLICY).saga();
        sagas.update(started);

        assertThatThrownBy(() -> sagas.update(started)).isInstanceOf(SagaConcurrentModification.class);
        assertThat(sagas.findById(saga.id()).orElseThrow().version()).isEqualTo(1);
    }

    @Test
    void onlyOverdueSagasThatAreWaitingAreDue() {
        PaymentAllocationSaga overdue = startedSaga("key-1", NOW);
        PaymentAllocationSaga notYet = startedSaga("key-2", NOW.plus(Duration.ofMinutes(10)));
        storedSaga(storedPayment("key-3"));

        var due = sagas.findDue(NOW.plus(POLICY.timeout()), 10);

        assertThat(due).containsExactly(overdue.id());
        assertThat(sagas.findDue(NOW.plus(Duration.ofHours(1)), 10)).containsExactly(overdue.id(), notYet.id());
        assertThat(sagas.findDue(NOW.plus(Duration.ofHours(1)), 1)).hasSize(1);
    }

    private PaymentAllocationSaga startedSaga(String key, Instant startedAt) {
        PaymentAllocationSaga saga = storedSaga(storedPayment(key)).handle(new SagaInput.Start(startedAt), POLICY)
            .saga();
        sagas.update(saga);
        return saga;
    }

    // ---- refunds -------------------------------------------------------------------------------------------

    @Test
    void aRefundIsCreatedOnceAndIssuedOnce() {
        Payment payment = storedPayment("key-1");
        PaymentAllocationSaga saga = storedSaga(payment);
        Refund refund = Refund.pending(payment.id(), saga.id(), eur("50"), RefundCause.EXCESS, NOW);

        refunds.insertIfAbsent(refund);
        refunds.insertIfAbsent(refund);

        assertThat(count("refunds")).isEqualTo(1);
        assertThat(refunds.findPending(10)).containsExactly(refund);
        assertThat(refunds.findForPayment(payment.id())).containsExactly(refund);

        refunds.recordFailure(refund.id(), "gateway timeout");
        assertThat(refunds.findPending(10)).singleElement().satisfies(r -> {
            assertThat(r.attempts()).isEqualTo(1);
            assertThat(r.lastError()).isEqualTo("gateway timeout");
        });

        assertThat(refunds.markIssued(refund.id(), NOW)).isTrue();
        assertThat(refunds.markIssued(refund.id(), NOW)).as("the second worker loses").isFalse();
        assertThat(refunds.findPending(10)).isEmpty();
        assertThat(refunds.findForPayment(payment.id())).singleElement().satisfies(r -> {
            assertThat(r.status()).isEqualTo(RefundStatus.ISSUED);
            assertThat(r.issuedAt()).isEqualTo(NOW);
            assertThat(r.lastError()).isNull();
        });
    }

    // ---- loan view -----------------------------------------------------------------------------------------

    @Test
    void theLoanViewKeepsTheCurrencyAndIgnoresOlderEvents() {
        LoanId loan = new LoanId(UUID.randomUUID());

        views.upsert(loan, "EUR", "DRAFT", NOW);
        views.upsert(loan, null, "ACTIVE", NOW.plusSeconds(1));
        assertThat(views.find(loan)).hasValueSatisfying(view -> {
            assertThat(view.currency()).isEqualTo("EUR");
            assertThat(view.state()).isEqualTo("ACTIVE");
        });

        views.upsert(loan, null, "DRAFT", NOW.minusSeconds(5));
        assertThat(views.find(loan).orElseThrow().state()).isEqualTo("ACTIVE");
        assertThat(views.find(new LoanId(UUID.randomUUID()))).isEmpty();
    }

    // ---- inbox ---------------------------------------------------------------------------------------------

    @Test
    void theInboxDeduplicatesAndRollsBackWithTheWork() {
        UUID id = UUID.randomUUID();
        assertThat(inbox.firstDelivery(id)).isTrue();
        assertThat(inbox.firstDelivery(id)).isFalse();

        UUID rolledBack = UUID.randomUUID();
        assertThatThrownBy(() -> TX.executeWithoutResult(status -> {
            assertThat(inbox.firstDelivery(rolledBack)).isTrue();
            throw new IllegalStateException("boom");
        })).isInstanceOf(IllegalStateException.class);
        assertThat(inbox.firstDelivery(rolledBack)).isTrue();
    }

    // ---- outbox --------------------------------------------------------------------------------------------

    @Test
    void theWriterKeepsMessagesOfOneTransactionInOrderAndTheRelayHandsThemOverOldestFirst() {
        EnvelopeBuilder envelopes = new EnvelopeBuilder() {
            @Override
            public Built applyPaymentToLoan(SagaMessages.ApplyPaymentToLoan command, Instant now) {
                return new Built("loan.commands.v1", command.loanId().toString(), "payment.ApplyPaymentToLoan.v1",
                    "{\"id\":\"" + command.commandId() + "\"}", "{}");
            }

            @Override
            public Built event(PaymentEvent event, UUID messageId, Instant now) {
                return new Built("payment.events.v1", event.loanId().toString(), "payment.PaymentCompleted.v1",
                    "{\"id\":\"" + messageId + "\"}", "{}");
            }
        };
        var writer = new OutboxWriter(outbox, CLOCK, envelopes);
        Payment payment = storedPayment("key-1");
        PaymentAllocationSaga saga = PaymentAllocationSaga.begin(payment.id(), payment.loanId(), payment.amount());

        TX.executeWithoutResult(status -> {
            writer.sendApplyPayment(new SagaMessages.ApplyPaymentToLoan(saga.id(), saga.commandId(), payment.id(),
                payment.loanId(), payment.amount(), payment.receivedOn()));
            writer.publish(new PaymentCompleted(payment.id(), payment.loanId(), eur("1"), eur("1"), eur("0"),
                LocalDate.parse("2030-01-15")));
            writer.sendApplyPayment(new SagaMessages.ApplyPaymentToLoan(saga.id(), saga.commandId(), payment.id(),
                payment.loanId(), payment.amount(), payment.receivedOn()));
        });

        List<JdbcOutbox.OutboxRow> seen = new ArrayList<>();
        assertThat(outbox.relayBatch(10, seen::add)).isEqualTo(3);

        assertThat(seen).extracting(JdbcOutbox.OutboxRow::topic)
            .containsExactly("loan.commands.v1", "payment.events.v1", "loan.commands.v1");
        assertThat(seen.get(0).messageKey()).isEqualTo(payment.loanId().toString());
        assertThat(seen.get(0).envelope()).contains(saga.commandId().toString());
        assertThat(seen.get(2).envelope()).as("a resend carries the same envelope id")
            .isEqualTo(seen.get(0).envelope());
        assertThat(outbox.relayBatch(10, seen::add)).as("published rows are not relayed again").isZero();
        assertThat(JDBC.sql("SELECT count(*) FROM outbox WHERE published_at IS NOT NULL").query(Long.class).single())
            .isEqualTo(3);
    }

    @Test
    void aFailingHandlerStopsTheBatchAndCountsTheAttempt() {
        UUID first = UUID.randomUUID();
        UUID second = UUID.randomUUID();
        TX.executeWithoutResult(status -> {
            outbox.append(first, "t", "k", "type", "{}", "{}", NOW);
            outbox.append(second, "t", "k", "type", "{}", "{}", NOW.plusSeconds(1));
        });

        int published = outbox.relayBatch(10, row -> {
            throw new IllegalStateException("broker down");
        });

        assertThat(published).isZero();
        assertThat(JDBC.sql("SELECT attempts FROM outbox WHERE id = :id").param("id", first).query(Integer.class)
            .single()).isEqualTo(1);
        assertThat(JDBC.sql("SELECT attempts FROM outbox WHERE id = :id").param("id", second).query(Integer.class)
            .single()).isZero();
        assertThat(outbox.relayBatch(10, row -> { })).isEqualTo(2);
        assertThat(outbox.deletePublishedBefore(NOW.plus(Duration.ofDays(3650)))).isEqualTo(2);
    }
}
