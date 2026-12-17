package dev.architecturelearner.loanservicing.loan.bootstrap;

import dev.architecturelearner.loanservicing.loan.application.port.in.ActivateLoan;
import dev.architecturelearner.loanservicing.loan.application.port.in.ApplyPayment;
import dev.architecturelearner.loanservicing.loan.application.port.in.OriginateLoan;
import dev.architecturelearner.loanservicing.loan.domain.model.BorrowerId;
import dev.architecturelearner.loanservicing.loan.domain.model.InterestRate;
import dev.architecturelearner.loanservicing.loan.domain.model.Loan;
import dev.architecturelearner.loanservicing.loan.domain.model.Money;
import dev.architecturelearner.loanservicing.loan.domain.model.PaymentId;
import dev.architecturelearner.loanservicing.loan.domain.model.Term;
import org.junit.jupiter.api.AfterEach;
import org.junit.jupiter.api.BeforeEach;
import org.junit.jupiter.api.Test;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.boot.test.context.SpringBootTest;

import javax.sql.DataSource;
import java.math.BigDecimal;
import java.time.LocalDate;
import java.util.Currency;
import java.util.UUID;

import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

/** ADR-0020: the loan rows and the outbox rows commit together or not at all. */
@SpringBootTest
class AtomicityTest {

    @Autowired OriginateLoan originateLoan;
    @Autowired ActivateLoan activateLoan;
    @Autowired ApplyPayment applyPayment;
    @Autowired DataSource dataSource;

    private TestDb db;
    private final BorrowerId borrower = new BorrowerId(UUID.randomUUID());

    @BeforeEach
    void setUp() {
        db = new TestDb(dataSource);
        db.execute("CREATE OR REPLACE FUNCTION force_failure() RETURNS trigger AS $$ "
                + "BEGIN RAISE EXCEPTION 'forced failure'; END $$ LANGUAGE plpgsql");
    }

    @AfterEach
    void removeTriggers() {
        db.execute("DROP TRIGGER IF EXISTS force_failure ON installments");
        db.execute("DROP TRIGGER IF EXISTS force_failure ON outbox");
    }

    private void failInsertsInto(String table) {
        db.execute("CREATE TRIGGER force_failure BEFORE INSERT ON " + table
                + " FOR EACH ROW EXECUTE FUNCTION force_failure()");
    }

    private Loan originate() {
        return originateLoan.execute(new OriginateLoan.Command(borrower,
                new Money(new BigDecimal("1000.00"), Currency.getInstance("EUR")), InterestRate.ofPercent("12"),
                new Term(3), LocalDate.now().plusMonths(1)));
    }

    @Test
    void aFailureWritingInstallmentsLeavesNoLoanAndNoEvents() {
        long outboxBefore = db.count("SELECT count(*) FROM outbox");
        failInsertsInto("installments");

        assertThatThrownBy(this::originate).hasMessageContaining("forced failure");

        assertThat(db.count("SELECT count(*) FROM loans WHERE borrower_id = ?", borrower.value())).isZero();
        assertThat(db.count("SELECT count(*) FROM outbox")).isEqualTo(outboxBefore);
    }

    @Test
    void aFailureWritingTheOutboxLeavesNoLoanAndNoInstallments() {
        long outboxBefore = db.count("SELECT count(*) FROM outbox");
        long installmentsBefore = db.count("SELECT count(*) FROM installments");
        failInsertsInto("outbox");

        assertThatThrownBy(this::originate).hasMessageContaining("forced failure");

        assertThat(db.count("SELECT count(*) FROM loans WHERE borrower_id = ?", borrower.value())).isZero();
        assertThat(db.count("SELECT count(*) FROM installments")).isEqualTo(installmentsBefore);
        assertThat(db.count("SELECT count(*) FROM outbox")).isEqualTo(outboxBefore);
    }

    @Test
    void aFailureWritingTheOutboxDuringAPaymentRollsTheLoanBack() {
        Loan loan = originate();
        activateLoan.execute(new ActivateLoan.Command(loan.id()));
        long outboxBefore = db.count("SELECT count(*) FROM outbox");
        failInsertsInto("outbox");

        assertThatThrownBy(() -> applyPayment.execute(new ApplyPayment.Command(loan.id(), PaymentId.newId(),
                new Money(new BigDecimal("100.00"), Currency.getInstance("EUR"))))).hasMessageContaining("forced failure");

        assertThat(db.count("SELECT count(*) FROM installments WHERE loan_id = ? AND (principal_paid > 0 OR interest_paid > 0)",
                loan.id().value())).isZero();
        assertThat(db.count("SELECT version FROM loans WHERE id = ?", loan.id().value())).isEqualTo(1);
        assertThat(db.count("SELECT count(*) FROM outbox")).isEqualTo(outboxBefore);
    }

    @Test
    void aSuccessfulCommandWritesLoanAndEventsTogether() {
        long outboxBefore = db.count("SELECT count(*) FROM outbox");
        Loan loan = originate();

        assertThat(db.count("SELECT count(*) FROM loans WHERE id = ?", loan.id().value())).isEqualTo(1);
        assertThat(db.count("SELECT count(*) FROM installments WHERE loan_id = ?", loan.id().value())).isEqualTo(3);
        assertThat(db.count("SELECT count(*) FROM outbox WHERE aggregate_id = ? AND published_at IS NULL",
                loan.id().value())).isEqualTo(1);
        assertThat(db.count("SELECT count(*) FROM outbox")).isEqualTo(outboxBefore + 1);
    }
}
