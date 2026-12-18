package dev.architecturelearner.loanservicing.loan.adapter.persistence;

import dev.architecturelearner.loanservicing.loan.application.error.ConcurrentModification;
import dev.architecturelearner.loanservicing.loan.domain.model.Active;
import dev.architecturelearner.loanservicing.loan.domain.model.Closed;
import dev.architecturelearner.loanservicing.loan.domain.model.Delinquent;
import dev.architecturelearner.loanservicing.loan.domain.model.Draft;
import dev.architecturelearner.loanservicing.loan.domain.model.Loan;
import dev.architecturelearner.loanservicing.loan.domain.model.LoanId;
import dev.architecturelearner.loanservicing.loan.domain.model.PaidInFull;
import org.junit.jupiter.api.BeforeEach;
import org.junit.jupiter.api.Test;

import java.time.LocalDate;
import java.util.ArrayList;
import java.util.List;
import java.util.Map;
import java.util.concurrent.CyclicBarrier;
import java.util.concurrent.ExecutionException;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import java.util.concurrent.Future;
import java.util.concurrent.TimeUnit;

import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

class JdbcLoanRepositoryTest {

    private final PostgresFixture db = new PostgresFixture();

    @BeforeEach
    void clean() {
        db.clean();
    }

    private Loan roundTrip(Loan loan) {
        db.inTx(() -> db.loans.save(loan));
        return db.loans.findById(loan.id()).orElseThrow();
    }

    private void assertSame(Loan loaded, Loan saved) {
        assertThat(loaded).isEqualTo(saved);
        assertThat(loaded.borrower()).isEqualTo(saved.borrower());
        assertThat(loaded.principal()).isEqualTo(saved.principal());
        assertThat(loaded.rate()).isEqualTo(saved.rate());
        assertThat(loaded.term()).isEqualTo(saved.term());
        assertThat(loaded.schedule()).isEqualTo(saved.schedule());
        assertThat(loaded.state()).isEqualTo(saved.state());
        assertThat(loaded.outstanding()).isEqualTo(saved.outstanding());
        assertThat(loaded.pullEvents()).isEmpty();
    }

    @Test
    void aDraftLoanSurvivesTheRoundTrip() {
        Loan saved = Loans.draft();
        Loan loaded = roundTrip(saved);
        assertSame(loaded, saved);
        assertThat(loaded.state()).isEqualTo(new Draft());
        assertThat(loaded.schedule().installments()).hasSize(12);
    }

    @Test
    void anActiveLoanSurvivesTheRoundTrip() {
        Loan saved = Loans.active();
        assertSame(roundTrip(saved), saved);
        assertThat(saved.state()).isEqualTo(new Active(Loans.ACTIVATED));
    }

    @Test
    void aPartiallyPaidLoanKeepsEveryPaidAmount() {
        Loan saved = Loans.partiallyPaid();
        Loan loaded = roundTrip(saved);
        assertSame(loaded, saved);
        assertThat(loaded.schedule().installments().get(0).interestPaid().amount()).isEqualByComparingTo("6.00");
    }

    @Test
    void aDelinquentLoanKeepsItsSinceDateAndDaysPastDue() {
        Loan saved = Loans.delinquent();
        Loan loaded = roundTrip(saved);
        assertSame(loaded, saved);
        assertThat(loaded.state()).isInstanceOf(Delinquent.class);
        assertThat(((Delinquent) loaded.state()).daysPastDue()).isPositive();
    }

    @Test
    void aPaidInFullLoanSurvivesTheRoundTrip() {
        Loan saved = Loans.paidInFull();
        Loan loaded = roundTrip(saved);
        assertSame(loaded, saved);
        assertThat(loaded.state()).isInstanceOf(PaidInFull.class);
        assertThat(loaded.outstanding().isZero()).isTrue();
    }

    @Test
    void aClosedLoanSurvivesTheRoundTrip() {
        Loan saved = Loans.closed();
        Loan loaded = roundTrip(saved);
        assertSame(loaded, saved);
        assertThat(loaded.state()).isEqualTo(new Closed(LocalDate.of(2025, 2, 2)));
    }

    @Test
    void anUnknownLoanIsEmpty() {
        assertThat(db.loans.findById(LoanId.newId())).isEmpty();
    }

    @Test
    void theVersionStartsAtOneAndGrowsWithEverySave() {
        Loan loan = Loans.draft();
        assertThat(loan.version()).isZero();

        Loan first = roundTrip(loan);
        assertThat(first.version()).isEqualTo(1);

        first.activate(Loans.ACTIVATED);
        db.inTx(() -> db.loans.save(first));
        Loan second = db.loans.findById(first.id()).orElseThrow();
        assertThat(second.version()).isEqualTo(2);
        assertThat(second.state()).isEqualTo(new Active(Loans.ACTIVATED));
    }

    @Test
    void interestRatesComeBackWithoutTheColumnsPadding() {
        for (String rate : List.of("0", "6", "6.5", "5.25", "4.1234", "100")) {
            Loan saved = Loans.draft(rate);
            Loan loaded = roundTrip(saved);
            assertThat(loaded.rate().annualPercent().toPlainString()).as(rate).isEqualTo(rate);
        }
    }

    @Test
    void aRateWithMoreThanFourDecimalsIsRejectedAndNothingIsSaved() {
        Loan loan = Loans.draft("5.12345");
        assertThatThrownBy(() -> db.inTx(() -> db.loans.save(loan)))
                .isInstanceOf(IllegalArgumentException.class)
                .hasMessageContaining("4 decimals");
        assertThat(db.count("loans")).isZero();
        assertThat(db.count("installments")).isZero();
    }

    @Test
    void aRateWithOnlyTrailingZerosBeyondFourDecimalsIsAccepted() {
        Loan saved = Loans.draft("6.500000");
        assertThat(roundTrip(saved).rate().annualPercent()).isEqualByComparingTo("6.5");
    }

    @Test
    void savingAStaleLoanThrowsConcurrentModification() {
        Loan saved = Loans.active();
        db.inTx(() -> db.loans.save(saved));

        Loan mine = db.loans.findById(saved.id()).orElseThrow();
        Loan theirs = db.loans.findById(saved.id()).orElseThrow();
        theirs.applyPayment(Loans.paymentId(), Loans.eur("50.00"), LocalDate.of(2025, 2, 1));
        db.inTx(() -> db.loans.save(theirs));

        mine.applyPayment(Loans.paymentId(), Loans.eur("70.00"), LocalDate.of(2025, 2, 1));
        assertThatThrownBy(() -> db.inTx(() -> db.loans.save(mine)))
                .isInstanceOfSatisfying(ConcurrentModification.class,
                        e -> assertThat(e.loanId()).isEqualTo(saved.id().value()));

        Loan stored = db.loans.findById(saved.id()).orElseThrow();
        assertThat(stored.version()).isEqualTo(2);
        assertThat(stored.schedule()).isEqualTo(theirs.schedule());
    }

    @Test
    void aFailedSaveLeavesTheInstallmentsOfTheWinnerUntouched() {
        Loan saved = Loans.active();
        db.inTx(() -> db.loans.save(saved));
        Loan stale = db.loans.findById(saved.id()).orElseThrow();
        Loan winner = db.loans.findById(saved.id()).orElseThrow();
        winner.applyPayment(Loans.paymentId(), Loans.eur("50.00"), LocalDate.of(2025, 2, 1));
        db.inTx(() -> db.loans.save(winner));

        stale.applyPayment(Loans.paymentId(), Loans.eur("999.00"), LocalDate.of(2025, 2, 1));
        assertThatThrownBy(() -> db.inTx(() -> db.loans.save(stale))).isInstanceOf(ConcurrentModification.class);

        assertThat(db.loans.findById(saved.id()).orElseThrow().schedule()).isEqualTo(winner.schedule());
    }

    @Test
    void savingANewLoanTwiceFailsBecauseTheSecondCopyStillHasVersionZero() {
        Loan loan = Loans.draft();
        db.inTx(() -> db.loans.save(loan));
        assertThatThrownBy(() -> db.inTx(() -> db.loans.save(loan))).isInstanceOf(ConcurrentModification.class);
    }

    @Test
    void twoThreadsSavingTheSameVersionLetExactlyOneWin() throws Exception {
        Loan saved = Loans.active();
        db.inTx(() -> db.loans.save(saved));
        CyclicBarrier bothLoaded = new CyclicBarrier(2);
        ExecutorService pool = Executors.newFixedThreadPool(2);
        try {
            List<Future<Boolean>> results = new ArrayList<>();
            for (String amount : List.of("30.00", "40.00")) {
                results.add(pool.submit(() -> db.tx.execute(status -> {
                    Loan loan = db.loans.findById(saved.id()).orElseThrow();
                    await(bothLoaded);
                    loan.applyPayment(Loans.paymentId(), Loans.eur(amount), LocalDate.of(2025, 2, 1));
                    db.loans.save(loan);
                    return true;
                })));
            }
            int wins = 0;
            int conflicts = 0;
            for (Future<Boolean> result : results) {
                try {
                    wins += result.get(30, TimeUnit.SECONDS) ? 1 : 0;
                } catch (ExecutionException e) {
                    assertThat(e.getCause()).isInstanceOf(ConcurrentModification.class);
                    conflicts++;
                }
            }
            assertThat(wins).isEqualTo(1);
            assertThat(conflicts).isEqualTo(1);
        } finally {
            pool.shutdownNow();
        }
        Loan stored = db.loans.findById(saved.id()).orElseThrow();
        assertThat(stored.version()).isEqualTo(2);
        // Exactly one of the two payments is in the schedule, not both and not a mix.
        var paid = stored.schedule().installments().stream()
                .map(i -> i.principalPaid().plus(i.interestPaid()).amount()).reduce(java.math.BigDecimal.ZERO,
                        java.math.BigDecimal::add);
        assertThat(paid).isIn(new java.math.BigDecimal("30.00"), new java.math.BigDecimal("40.00"));
    }

    @Test
    void onlyChangedInstallmentsAreRewritten() {
        Loan saved = Loans.active();
        db.inTx(() -> db.loans.save(saved));
        Map<Integer, String> before = rowVersions();

        Loan loan = db.loans.findById(saved.id()).orElseThrow();
        // Settles installment 1 (about 103.28) and spills into installment 2.
        loan.applyPayment(Loans.paymentId(), Loans.eur("110.00"), LocalDate.of(2025, 2, 1));
        db.inTx(() -> db.loans.save(loan));
        Map<Integer, String> after = rowVersions();

        assertThat(after).hasSameSizeAs(before);
        assertThat(after.get(1)).isNotEqualTo(before.get(1));
        assertThat(after.get(2)).isNotEqualTo(before.get(2));
        for (int number = 3; number <= 12; number++) {
            assertThat(after.get(number)).as("installment " + number).isEqualTo(before.get(number));
        }
    }

    @Test
    void savingRequiresATransaction() {
        assertThatThrownBy(() -> db.loans.save(Loans.draft())).isInstanceOf(IllegalStateException.class);
        assertThat(db.count("loans")).isZero();
    }

    /** Postgres' hidden xmin changes whenever a row is written, so an untouched row keeps its value. */
    private Map<Integer, String> rowVersions() {
        Map<Integer, String> result = new java.util.HashMap<>();
        db.jdbc.sql("SELECT number, CAST(xmin AS text) AS written FROM installments")
                .query((rs, n) -> result.put(rs.getInt("number"), rs.getString("written")))
                .list();
        return result;
    }

    private static void await(CyclicBarrier barrier) {
        try {
            barrier.await(20, TimeUnit.SECONDS);
        } catch (Exception e) {
            throw new IllegalStateException(e);
        }
    }
}
