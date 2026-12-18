package dev.architecturelearner.loanservicing.loan.domain.model;

import net.jqwik.api.Arbitraries;
import net.jqwik.api.Arbitrary;
import net.jqwik.api.ForAll;
import net.jqwik.api.Property;
import net.jqwik.api.Provide;

import java.math.BigDecimal;
import java.time.LocalDate;
import java.util.Currency;
import java.util.List;
import java.util.UUID;

import static org.assertj.core.api.Assertions.assertThat;

/** ADR-0012 properties, 1000 tries each. */
class LoanPropertiesTest {

    static final Currency EUR = Currency.getInstance("EUR");
    static final LocalDate FIRST_DUE = LocalDate.of(2025, 1, 31);

    static Money cents(long cents) {
        return new Money(BigDecimal.valueOf(cents, 2), EUR);
    }

    @Provide
    Arbitrary<Money> principals() {
        return Arbitraries.longs().between(1, 1_000_000_000L).map(LoanPropertiesTest::cents);
    }

    @Provide
    Arbitrary<InterestRate> rates() {
        return Arbitraries.bigDecimals().between(BigDecimal.ZERO, new BigDecimal("100")).ofScale(2)
            .map(InterestRate::new);
    }

    @Provide
    Arbitrary<Term> terms() {
        return Arbitraries.integers().between(1, 360).map(Term::new);
    }

    @Provide
    Arbitrary<List<Money>> payments() {
        return Arbitraries.longs().between(1, 500_000_000L).map(LoanPropertiesTest::cents).list().ofMaxSize(12);
    }

    static Loan active(Money principal, InterestRate rate, Term term) {
        Loan loan = Loan.originate(LoanId.newId(), new BorrowerId(UUID.randomUUID()), principal, rate, term, FIRST_DUE);
        loan.activate(FIRST_DUE);
        return loan;
    }

    @Property(tries = 1000)
    void schedule_principal_sums_to_loan_principal(@ForAll("principals") Money principal,
                                                   @ForAll("rates") InterestRate rate,
                                                   @ForAll("terms") Term term) {
        RepaymentSchedule schedule = RepaymentSchedule.annuity(principal, rate, term, FIRST_DUE);
        Money total = Money.zero(EUR);
        for (Installment i : schedule.installments()) {
            total = total.plus(i.principalDue());
        }
        assertThat(schedule.installments()).hasSize(term.months());
        assertThat(total).isEqualTo(principal);
    }

    @Property(tries = 1000)
    void payments_never_make_a_balance_negative(@ForAll("principals") Money principal,
                                                @ForAll("rates") InterestRate rate,
                                                @ForAll("terms") Term term,
                                                @ForAll("payments") List<Money> payments) {
        Loan loan = active(principal, rate, term);
        for (Money payment : payments) {
            if (loan.state() instanceof PaidInFull) {
                break;
            }
            PaymentApplication result = loan.applyPayment(new PaymentId(UUID.randomUUID()), payment, FIRST_DUE);
            assertThat(result.excess().amount().signum()).isGreaterThanOrEqualTo(0);
            assertThat(result.applied().plus(result.excess())).isEqualTo(payment);
            assertThat(loan.outstandingBalance().amount().signum()).isGreaterThanOrEqualTo(0);
            for (Installment i : loan.schedule().installments()) {
                assertThat(i.principalOutstanding().amount().signum()).isGreaterThanOrEqualTo(0);
                assertThat(i.interestOutstanding().amount().signum()).isGreaterThanOrEqualTo(0);
            }
        }
    }

    @Property(tries = 1000)
    void outstanding_equals_principal_minus_principal_paid(@ForAll("principals") Money principal,
                                                           @ForAll("rates") InterestRate rate,
                                                           @ForAll("terms") Term term,
                                                           @ForAll("payments") List<Money> payments) {
        Loan loan = active(principal, rate, term);
        for (Money payment : payments) {
            if (loan.state() instanceof PaidInFull) {
                break;
            }
            loan.applyPayment(new PaymentId(UUID.randomUUID()), payment, FIRST_DUE);
            Money principalPaid = Money.zero(EUR);
            for (Installment i : loan.schedule().installments()) {
                principalPaid = principalPaid.plus(i.principalPaid());
            }
            assertThat(loan.outstandingBalance()).isEqualTo(principal.minus(principalPaid));
        }
    }

    @Property(tries = 1000)
    void money_addition_is_associative(@ForAll long a, @ForAll long b, @ForAll long c) {
        Money x = cents(a / 4);
        Money y = cents(b / 4);
        Money z = cents(c / 4);
        assertThat(x.plus(y).plus(z)).isEqualTo(x.plus(y.plus(z)));
    }
}
