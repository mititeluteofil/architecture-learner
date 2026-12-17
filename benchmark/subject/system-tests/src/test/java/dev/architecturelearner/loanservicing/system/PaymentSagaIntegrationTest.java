package dev.architecturelearner.loanservicing.system;

import dev.architecturelearner.loanservicing.loan.application.port.in.ActivateLoan;
import dev.architecturelearner.loanservicing.loan.application.port.in.GetLoan;
import dev.architecturelearner.loanservicing.loan.application.port.in.OriginateLoan;
import dev.architecturelearner.loanservicing.loan.domain.model.BorrowerId;
import dev.architecturelearner.loanservicing.loan.domain.model.InterestRate;
import dev.architecturelearner.loanservicing.loan.domain.model.LoanId;
import dev.architecturelearner.loanservicing.loan.domain.model.Money;
import dev.architecturelearner.loanservicing.loan.domain.model.Term;
import org.junit.jupiter.api.AfterAll;
import org.junit.jupiter.api.BeforeAll;
import org.junit.jupiter.api.MethodOrderer;
import org.junit.jupiter.api.Order;
import org.junit.jupiter.api.Test;
import org.junit.jupiter.api.TestMethodOrder;
import org.springframework.context.ConfigurableApplicationContext;
import org.springframework.core.ParameterizedTypeReference;
import org.springframework.http.MediaType;
import org.springframework.jdbc.core.simple.JdbcClient;
import org.springframework.web.client.RestClient;

import java.math.BigDecimal;
import java.time.Duration;
import java.time.LocalDate;
import java.util.Currency;
import java.util.List;
import java.util.Map;
import java.util.UUID;

import static org.assertj.core.api.Assertions.assertThat;
import static org.awaitility.Awaitility.await;

/**
 * The saga across both services, as separate Spring contexts in one JVM over one Postgres (two schemas, two users)
 * and one Kafka: the three paths of the plan, and the loan-service restart that must not apply a payment twice.
 */
@TestMethodOrder(MethodOrderer.OrderAnnotation.class)
class PaymentSagaIntegrationTest {

    private static final Currency EUR = Currency.getInstance("EUR");
    private static final ParameterizedTypeReference<Map<String, Object>> JSON = new ParameterizedTypeReference<>() {};
    private static final Duration SLOW = Duration.ofSeconds(90);

    private static ConfigurableApplicationContext loanService;
    private static ConfigurableApplicationContext paymentsService;
    private static RestClient payments;
    private static final JdbcClient DB = SystemTestEnvironment.admin();

    @BeforeAll
    static void start() {
        loanService = SystemTestEnvironment.startLoanService();
        paymentsService = SystemTestEnvironment.startPaymentsService();
        payments = RestClient.create("http://localhost:" + SystemTestEnvironment.port(paymentsService));
    }

    @AfterAll
    static void stop() {
        paymentsService.close();
        if (loanService.isActive()) {
            loanService.close();
        }
    }

    // ---- helpers -------------------------------------------------------------------------------------------

    private static Money eur(String amount) {
        return new Money(new BigDecimal(amount), EUR);
    }

    /** An active 12-month loan of {@code principal} EUR, created through loan-service's own use cases. */
    private static LoanId activeLoan(String principal) {
        LoanId id = loanService.getBean(OriginateLoan.class).originate(new OriginateLoan.Command(
            new BorrowerId(UUID.randomUUID()), eur(principal), new InterestRate(new BigDecimal("6")), new Term(12),
            LocalDate.now().plusMonths(1)));
        loanService.getBean(ActivateLoan.class).activate(new ActivateLoan.Command(id));
        return id;
    }

    private static Money balance(LoanId id) {
        return loanService.getBean(GetLoan.class).get(new GetLoan.Query(id)).outstandingBalance();
    }

    /** Interest and principal over the whole schedule: what it takes to pay the loan off. */
    private static BigDecimal totalDue(LoanId id) {
        return loanService.getBean(GetLoan.class).get(new GetLoan.Query(id)).schedule().installments().stream()
            .map(i -> i.principalDue().amount().add(i.interestDue().amount())).reduce(BigDecimal.ZERO, BigDecimal::add);
    }

    /** What the loan has taken so far, interest and principal: a payment applied twice would show up here. */
    private static BigDecimal totalPaid(LoanId id) {
        return loanService.getBean(GetLoan.class).get(new GetLoan.Query(id)).schedule().installments().stream()
            .map(i -> i.principalPaid().amount().add(i.interestPaid().amount())).reduce(BigDecimal.ZERO, BigDecimal::add);
    }

    private static Map<String, Object> pay(Object loanId, String amount, String key) {
        var response = payments.post().uri("/v1/payments").header("Idempotency-Key", key)
            .contentType(MediaType.APPLICATION_JSON)
            .body(Map.of("loanId", loanId.toString(), "amount", Map.of("amount", amount, "currency", "EUR"),
                "receivedOn", LocalDate.now().toString()))
            .retrieve().toEntity(JSON);
        assertThat(response.getStatusCode().value()).isEqualTo(202);
        return response.getBody();
    }

    private static Map<String, Object> payment(Object id) {
        return payments.get().uri("/v1/payments/" + id).retrieve().body(JSON);
    }

    private static Map<String, Object> awaitStatus(Object paymentId, String status) {
        await().atMost(SLOW).pollInterval(Duration.ofMillis(300)).untilAsserted(() ->
            assertThat(payment(paymentId)).containsEntry("status", status));
        return payment(paymentId);
    }

    private static String amountOf(Object money) {
        return (String) ((Map<?, ?>) money).get("amount");
    }

    private static long count(String sql, Object... params) {
        var statement = DB.sql(sql);
        for (int i = 0; i < params.length; i++) {
            statement = statement.param(i + 1, params[i]);
        }
        return statement.query(Long.class).single();
    }

    private static UUID commandOf(Object paymentId) {
        return DB.sql("SELECT command_id FROM payments.payment_sagas WHERE payment_id = ?")
            .param(UUID.fromString(paymentId.toString())).query(UUID.class).single();
    }

    // ---- the three paths -----------------------------------------------------------------------------------

    @Test
    @Order(1)
    void anExactPaymentIsAppliedToTheLoanAndTheSagaCompletes() {
        LoanId loan = activeLoan("1000");

        Map<String, Object> accepted = pay(loan, "100.00", "happy-" + loan);
        assertThat(accepted).containsEntry("status", "AWAITING_LOAN");
        Map<String, Object> done = awaitStatus(accepted.get("id"), "COMPLETED");

        assertThat(amountOf(done.get("applied"))).isEqualTo("100.00");
        assertThat(amountOf(done.get("excess"))).isEqualTo("0.00");
        assertThat(done.get("refunds")).asList().isEmpty();
        assertThat(totalPaid(loan)).isEqualByComparingTo("100");
        assertThat(count("SELECT count(*) FROM payments.outbox WHERE event_type = 'payment.PaymentCompleted.v1' "
            + "AND payload->'data'->>'paymentId' = ?", accepted.get("id").toString())).isEqualTo(1);
        // payments-service learned the loan's currency and state from loan.events.v1 (ADR-0022).
        await().atMost(SLOW).untilAsserted(() -> assertThat(DB.sql(
                "SELECT currency || '/' || state FROM payments.loan_view WHERE loan_id = ?")
            .param(loan.value()).query(String.class).optional()).hasValue("EUR/ACTIVE"));
    }

    @Test
    @Order(2)
    void anOverpaymentAppliesWhatTheLoanOwesAndRefundsTheExcess() {
        LoanId loan = activeLoan("100");
        BigDecimal owed = totalDue(loan);
        BigDecimal excess = new BigDecimal("50.00");
        String paid = owed.add(excess).setScale(2).toPlainString();

        Map<String, Object> accepted = pay(loan, paid, "over-" + loan);
        Map<String, Object> done = awaitStatus(accepted.get("id"), "COMPLETED");

        assertThat(new BigDecimal(amountOf(done.get("applied")))).isEqualByComparingTo(owed);
        assertThat(new BigDecimal(amountOf(done.get("excess")))).isEqualByComparingTo(excess);
        assertThat(done.get("refunds")).asList().singleElement().satisfies(refund -> {
            Map<?, ?> map = (Map<?, ?>) refund;
            assertThat(map.get("cause")).isEqualTo("EXCESS");
            assertThat(map.get("status")).isEqualTo("ISSUED");
            assertThat(new BigDecimal(amountOf(map.get("amount")))).isEqualByComparingTo(excess);
        });
        assertThat(balance(loan).amount()).isEqualByComparingTo(BigDecimal.ZERO);
        assertThat(totalPaid(loan)).isEqualByComparingTo(owed);
        assertThat(DB.sql("SELECT event_type FROM payments.outbox WHERE topic = 'payment.events.v1' "
                + "AND payload->'data'->>'paymentId' = ? ORDER BY occurred_at")
            .param(accepted.get("id").toString()).query(String.class).list())
            .containsExactly("payment.RefundIssued.v1", "payment.PaymentCompleted.v1");
    }

    @Test
    @Order(3)
    void aPaymentForALoanThatDoesNotExistIsRejectedAndRefundedInFull() {
        Map<String, Object> accepted = pay(LoanId.newId(), "75.00", "unknown-" + UUID.randomUUID());

        Map<String, Object> done = awaitStatus(accepted.get("id"), "REFUNDED");

        assertThat(done).containsEntry("rejectionReason", "NOT_FOUND");
        assertThat(done.get("refunds")).asList().singleElement().satisfies(refund -> {
            Map<?, ?> map = (Map<?, ?>) refund;
            assertThat(map.get("cause")).isEqualTo("REJECTED");
            assertThat(map.get("status")).isEqualTo("ISSUED");
            assertThat(amountOf(map.get("amount"))).isEqualTo("75.00");
        });
        assertThat(DB.sql("SELECT event_type FROM payments.outbox WHERE topic = 'payment.events.v1' "
                + "AND payload->'data'->>'paymentId' = ? ORDER BY occurred_at")
            .param(accepted.get("id").toString()).query(String.class).list())
            .containsExactly("payment.RefundIssued.v1", "payment.PaymentRefunded.v1");
    }

    @Test
    @Order(4)
    void aPaymentForAPaidOffLoanIsRefundedBecauseTheLoanIsClosed() {
        LoanId loan = activeLoan("100");
        String owed = totalDue(loan).setScale(2).toPlainString();
        awaitStatus(pay(loan, owed, "payoff-" + loan).get("id"), "COMPLETED");

        Map<String, Object> second = pay(loan, "10.00", "again-" + loan);
        Map<String, Object> done = awaitStatus(second.get("id"), "REFUNDED");

        assertThat(done).containsEntry("rejectionReason", "LOAN_CLOSED");
        assertThat(balance(loan).amount()).isEqualByComparingTo(BigDecimal.ZERO);
    }

    @Test
    @Order(5)
    void replayingTheKeyOfAPaymentDoesNotStartASecondSaga() {
        LoanId loan = activeLoan("1000");
        Map<String, Object> first = pay(loan, "20.00", "replay-" + loan);
        Map<String, Object> second = pay(loan, "20.00", "replay-" + loan);

        assertThat(second.get("id")).isEqualTo(first.get("id"));
        awaitStatus(first.get("id"), "COMPLETED");
        assertThat(count("SELECT count(*) FROM payments.payment_sagas s JOIN payments.payments p ON p.id = s.payment_id "
            + "WHERE p.loan_id = ?", loan.value())).isEqualTo(1);
        assertThat(count("SELECT count(*) FROM loan.outbox WHERE event_type = 'loan.PaymentApplied.v1' "
            + "AND aggregate_id = ?", loan.value())).isEqualTo(1);
    }

    // ---- loan-service goes away mid-saga -------------------------------------------------------------------

    @Test
    @Order(6)
    void whenLoanServiceIsDownTheSweeperResendsAndThePaymentIsAppliedExactlyOnce() {
        LoanId loan = activeLoan("1000");
        loanService.close();

        Map<String, Object> accepted = pay(loan, "100.00", "restart-" + loan);
        Object paymentId = accepted.get("id");
        UUID command = commandOf(paymentId);
        String sagaId = DB.sql("SELECT id::text FROM payments.payment_sagas WHERE payment_id = ?")
            .param(UUID.fromString(paymentId.toString())).query(String.class).single();

        // Nobody answers, so the sweeper sends the same command again (same envelope id) at least twice.
        await().atMost(SLOW).untilAsserted(() -> assertThat(count("SELECT count(*) FROM payments.outbox "
            + "WHERE event_type = 'payment.ApplyPaymentToLoan.v1' AND payload->'data'->>'sagaId' = ? "
            + "AND published_at IS NOT NULL", sagaId)).isGreaterThanOrEqualTo(3));
        assertThat(payment(paymentId)).containsEntry("status", "AWAITING_LOAN");
        assertThat(DB.sql("SELECT DISTINCT payload->>'id' FROM payments.outbox "
                + "WHERE event_type = 'payment.ApplyPaymentToLoan.v1' AND payload->'data'->>'sagaId' = ?")
            .param(sagaId).query(String.class).list()).containsExactly(command.toString());

        loanService = SystemTestEnvironment.startLoanService();
        awaitStatus(paymentId, "COMPLETED");

        assertThat(totalPaid(loan)).as("applied once, not once per copy of the command")
            .isEqualByComparingTo("100");
        assertThat(count("SELECT count(*) FROM loan.inbox WHERE message_id = ?", command)).isEqualTo(1);
        assertThat(count("SELECT count(*) FROM loan.outbox WHERE event_type = 'loan.PaymentApplied.v1' "
            + "AND aggregate_id = ?", loan.value())).isEqualTo(1);
        assertThat(count("SELECT count(*) FROM loan.outbox WHERE event_type = 'loan.PaymentAppliedToLoan.v1' "
            + "AND payload->>'commandId' = ?", command.toString())).isEqualTo(1);
        assertThat(count("SELECT count(*) FROM payments.outbox WHERE event_type = 'payment.PaymentCompleted.v1' "
            + "AND payload->'data'->>'paymentId' = ?", paymentId.toString())).isEqualTo(1);
        assertThat(List.of(payment(paymentId).get("status"))).containsExactly("COMPLETED");
    }
}
