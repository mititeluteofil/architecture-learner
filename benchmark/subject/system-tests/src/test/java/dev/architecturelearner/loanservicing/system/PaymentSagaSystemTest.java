package dev.architecturelearner.loanservicing.system;

import org.junit.jupiter.api.AfterAll;
import org.junit.jupiter.api.BeforeAll;
import org.junit.jupiter.api.Test;
import org.springframework.context.ConfigurableApplicationContext;

import java.math.BigDecimal;
import java.sql.Connection;
import java.sql.SQLException;
import java.sql.Statement;
import java.time.Duration;
import java.util.UUID;

import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

/**
 * Both services together over real Postgres and Kafka (ADR-0021..0024, ADR-0026): the saga's three paths, a loan that
 * is down while the saga runs, and the isolation between the two schemas.
 */
class PaymentSagaSystemTest {

    private static ConfigurableApplicationContext loan;
    private static ConfigurableApplicationContext payments;
    private static int paymentsPort;

    @BeforeAll
    static void start() {
        loan = Platform.startLoan();
        payments = Platform.startPayments();
        paymentsPort = Platform.port(payments);
    }

    @AfterAll
    static void stop() {
        if (payments != null) {
            payments.close();
        }
        if (loan != null && loan.isActive()) {
            loan.close();
        }
    }

    @Test
    void aPaymentWithinTheBalanceIsAppliedAndCompleted() throws Exception {
        int loanPort = Platform.port(loan);
        String loanId = Http.activeLoan(loanPort);
        String before = Http.outstanding(loanPort, loanId);

        String paymentId = Http.pay(paymentsPort, loanId, "400.00");

        assertThat(Http.awaitStatus(paymentsPort, paymentId, "COMPLETED")).isTrue();
        assertThat(new BigDecimal(Http.outstanding(loanPort, loanId))).isLessThan(new BigDecimal(before));
        assertThat(Platform.count("payments", "SELECT count(*) FROM payments WHERE id = ?::uuid AND applied_amount = 400", paymentId))
                .isEqualTo(1);
        assertThat(Platform.count("payments", "SELECT count(*) FROM refunds WHERE payment_id = ?::uuid", paymentId))
                .isZero();
    }

    @Test
    void anOverpaymentIsAppliedAndTheExcessIsRefunded() throws Exception {
        int loanPort = Platform.port(loan);
        String loanId = Http.activeLoan(loanPort);

        String paymentId = Http.pay(paymentsPort, loanId, "5000.00");

        assertThat(Http.awaitStatus(paymentsPort, paymentId, "COMPLETED")).isTrue();
        assertThat(Platform.count("payments", "SELECT count(*) FROM refunds WHERE payment_id = ?::uuid "
                + "AND reason = 'EXCESS'", paymentId)).isEqualTo(1);
        assertThat(new java.math.BigDecimal(Http.outstanding(loanPort, loanId))).isEqualByComparingTo("0.00");
    }

    @Test
    void aPaymentTheLoanRejectsIsRefunded() throws Exception {
        int loanPort = Platform.port(loan);
        String loanId = Http.draftLoan(loanPort);

        String paymentId = Http.pay(paymentsPort, loanId, "100.00");

        assertThat(Http.awaitStatus(paymentsPort, paymentId, "REFUNDED")).isTrue();
        assertThat(Platform.count("payments", "SELECT count(*) FROM refunds WHERE payment_id = ?::uuid "
                + "AND reason = 'REJECTED'", paymentId)).isEqualTo(1);
    }

    @Test
    void aLoanThatIsDownWhileTheSagaRunsAppliesThePaymentExactlyOnceAfterTheResend() throws Exception {
        int loanPort = Platform.port(loan);
        String loanId = Http.activeLoan(loanPort);
        String before = Http.outstanding(loanPort, loanId);
        loan.close();
        try {
            String paymentId = Http.pay(paymentsPort, loanId, "250.00");
            assertThat(Http.await(Duration.ofSeconds(30), () -> commands(paymentId) >= 1)).isTrue();
            // nobody answers: make the reply deadline pass, so that the sweeper resends the same command
            Platform.update("payments", "UPDATE payment_sagas SET deadline = now() - interval '1 second' "
                    + "WHERE payment_id = ?::uuid", paymentId);
            assertThat(Http.await(Duration.ofSeconds(30), () -> commands(paymentId) >= 2)).as("the resend").isTrue();
            assertThat(Http.status(paymentsPort, paymentId)).isEqualTo("AWAITING_LOAN");

            loan = Platform.startLoan();
            loanPort = Platform.port(loan);

            assertThat(Http.awaitStatus(paymentsPort, paymentId, "COMPLETED")).isTrue();
            // a control loan with the same terms, paid once through the normal path, shows what one application does
            String control = Http.activeLoan(loanPort);
            assertThat(Http.awaitStatus(paymentsPort, Http.pay(paymentsPort, control, "250.00"), "COMPLETED")).isTrue();
            assertThat(Http.outstanding(loanPort, loanId)).as("applied once, although the command was delivered twice")
                    .isEqualTo(Http.outstanding(loanPort, control)).isNotEqualTo(before);
            String commandId = commandId(paymentId);
            assertThat(Platform.count("loan", "SELECT count(*) FROM inbox WHERE message_id = ?::uuid", commandId))
                    .isEqualTo(1);
        } finally {
            if (!loan.isActive()) {
                loan = Platform.startLoan();
            }
        }
    }

    @Test
    void thePaymentsUserCannotReadTheLoanTables() {
        assertThatThrownBy(() -> Platform.count("payments", "SELECT count(*) FROM loan.loans"))
                .isInstanceOf(SQLException.class).hasMessageContaining("permission denied");
        assertThatThrownBy(() -> {
            try (Connection c = Platform.connect("loan"); Statement s = c.createStatement()) {
                s.executeQuery("SELECT count(*) FROM payments.payments");
            }
        }).isInstanceOf(SQLException.class).hasMessageContaining("permission denied");
    }

    private static long commands(String paymentId) {
        try {
            return Platform.count("payments", "SELECT count(*) FROM outbox WHERE event_type = "
                    + "'payments.ApplyPaymentToLoan.v1' AND payload->>'paymentId' = ?", paymentId);
        } catch (SQLException e) {
            throw new IllegalStateException(e);
        }
    }

    private static String commandId(String paymentId) throws SQLException {
        try (Connection c = Platform.connect("payments");
             var s = c.prepareStatement("SELECT DISTINCT payload->>'commandId' FROM outbox WHERE event_type = "
                     + "'payments.ApplyPaymentToLoan.v1' AND payload->>'paymentId' = ?")) {
            s.setString(1, paymentId);
            try (var r = s.executeQuery()) {
                r.next();
                String id = r.getString(1);
                assertThat(r.next()).as("a resend keeps its commandId").isFalse();
                return UUID.fromString(id).toString();
            }
        }
    }
}
