package dev.architecturelearner.loanservicing.loan.domain.model;

import net.jqwik.api.Arbitraries;
import net.jqwik.api.Arbitrary;
import net.jqwik.api.Combinators;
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
    static final Currency JPY = Currency.getInstance("JPY");
    static final LocalDate FIRST_DUE = LocalDate.of(2025, 2, 28);

    record Scenario(Money principal, InterestRate rate, Term term, List<Long> payments) {
    }

    @Provide
    Arbitrary<Scenario> scenarios() {
        Arbitrary<Money> principals = Arbitraries.oneOf(
                Arbitraries.longs().between(1, 1_000_000_000L).map(c -> new Money(BigDecimal.valueOf(c, 2), EUR)),
                Arbitraries.longs().between(1, 100_000_000L).map(c -> new Money(BigDecimal.valueOf(c, 0), JPY)));
        Arbitrary<InterestRate> rates = Arbitraries.integers().between(0, 10_000)
                .map(i -> new InterestRate(BigDecimal.valueOf(i, 2)));
        Arbitrary<Term> terms = Arbitraries.integers().between(1, 360).map(Term::new);
        Arbitrary<List<Long>> payments = Arbitraries.longs().between(1, 300_000_000L).list().ofMaxSize(15);
        return Combinators.combine(principals, rates, terms, payments).as(Scenario::new);
    }

    static Money pay(Currency currency, long units) {
        return new Money(BigDecimal.valueOf(units, currency.getDefaultFractionDigits()), currency);
    }

    static Loan activeLoan(Scenario s) {
        Loan loan = Loan.originate(LoanId.newId(), new BorrowerId(UUID.randomUUID()), s.principal(), s.rate(),
                s.term(), FIRST_DUE);
        loan.activate(FIRST_DUE.minusMonths(1));
        return loan;
    }

    static void applyAll(Loan loan, Scenario s, java.util.function.Consumer<Loan> afterEach) {
        Currency currency = s.principal().currency();
        for (long units : s.payments()) {
            if (loan.state() instanceof PaidInFull) {
                break;
            }
            loan.applyPayment(new PaymentId(UUID.randomUUID()), pay(currency, units), FIRST_DUE);
            afterEach.accept(loan);
        }
    }

    @Property(tries = 1000)
    void schedule_principal_sums_to_loan_principal(@ForAll("scenarios") Scenario s) {
        Loan loan = activeLoan(s);
        Money sum = Money.zero(s.principal().currency());
        for (Installment i : loan.schedule().installments()) {
            sum = sum.plus(i.principalDue());
        }
        assertThat(sum).isEqualTo(s.principal());
        assertThat(loan.schedule().installments()).hasSize(s.term().months());
    }

    @Property(tries = 1000)
    void payments_never_make_balances_negative(@ForAll("scenarios") Scenario s) {
        Loan loan = activeLoan(s);
        applyAll(loan, s, l -> {
            assertThat(l.outstanding().isNegative()).isFalse();
            for (Installment i : l.schedule().installments()) {
                assertThat(i.principalPaid().isNegative()).isFalse();
                assertThat(i.interestPaid().isNegative()).isFalse();
                assertThat(i.principalOutstanding().isNegative()).isFalse();
                assertThat(i.interestOutstanding().isNegative()).isFalse();
            }
        });
    }

    @Property(tries = 1000)
    void outstanding_equals_principal_minus_principal_paid(@ForAll("scenarios") Scenario s) {
        Loan loan = activeLoan(s);
        applyAll(loan, s, l -> assertOutstandingInvariant(l, s.principal()));
        assertOutstandingInvariant(loan, s.principal());
    }

    static void assertOutstandingInvariant(Loan loan, Money principal) {
        Money paid = Money.zero(principal.currency());
        for (Installment i : loan.schedule().installments()) {
            paid = paid.plus(i.principalPaid());
        }
        assertThat(loan.outstanding()).isEqualTo(principal.minus(paid));
    }
}
