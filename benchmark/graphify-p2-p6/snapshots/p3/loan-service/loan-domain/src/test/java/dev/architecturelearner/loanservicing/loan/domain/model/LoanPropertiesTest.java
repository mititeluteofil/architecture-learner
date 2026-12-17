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
    static final LocalDate FIRST = LocalDate.of(2025, 1, 31);

    record LoanSpec(long cents, int rateBasisPoints, int months) {
        Money principal() {
            return new Money(BigDecimal.valueOf(cents, 2), EUR);
        }

        Loan originate() {
            return Loan.originate(LoanId.newId(), new BorrowerId(UUID.randomUUID()), principal(),
                    new InterestRate(BigDecimal.valueOf(rateBasisPoints, 2)), new Term(months), FIRST);
        }
    }

    @Provide
    Arbitrary<LoanSpec> loans() {
        return Combinators.combine(
                Arbitraries.longs().between(1, 1_000_000_000L),
                Arbitraries.integers().between(0, 10_000),
                Arbitraries.integers().between(1, 360)).as(LoanSpec::new);
    }

    @Provide
    Arbitrary<List<Long>> payments() {
        return Arbitraries.longs().between(1, 50_000_000L).list().ofMaxSize(30);
    }

    @Property(tries = 1000)
    void schedulePrincipalSumsExactlyToLoanPrincipal(@ForAll("loans") LoanSpec spec) {
        Loan loan = spec.originate();
        BigDecimal sum = loan.schedule().installments().stream()
                .map(i -> i.principalDue().amount())
                .reduce(BigDecimal.ZERO, BigDecimal::add);
        assertThat(sum).isEqualByComparingTo(spec.principal().amount());
        assertThat(loan.schedule().installments()).hasSize(spec.months());
    }

    @Property(tries = 1000)
    void paymentsNeverMakeAnyBalanceNegative(@ForAll("loans") LoanSpec spec, @ForAll("payments") List<Long> cents) {
        Loan loan = spec.originate();
        loan.activate(FIRST);
        for (long c : cents) {
            if (!(loan.state() instanceof Active)) {
                break;
            }
            Money amount = new Money(BigDecimal.valueOf(c, 2), EUR);
            Money due = loan.schedule().totalOutstanding();
            PaymentApplication result = loan.applyPayment(PaymentId.newId(), amount, FIRST);
            assertThat(result.applied().plus(result.excess())).isEqualTo(amount);
            assertThat(result.applied().compareTo(due)).isLessThanOrEqualTo(0);
            assertThat(loan.schedule().totalOutstanding()).isEqualTo(due.minus(result.applied()));
            for (Installment i : loan.schedule().installments()) {
                assertThat(i.principalOutstanding().amount().signum()).isGreaterThanOrEqualTo(0);
                assertThat(i.interestOutstanding().amount().signum()).isGreaterThanOrEqualTo(0);
            }
            assertThat(loan.outstanding().amount().signum()).isGreaterThanOrEqualTo(0);
        }
    }

    @Property(tries = 1000)
    void outstandingEqualsPrincipalMinusPrincipalPaid(@ForAll("loans") LoanSpec spec,
                                                      @ForAll("payments") List<Long> cents) {
        Loan loan = spec.originate();
        loan.activate(FIRST);
        Money principalPaid = Money.zero(EUR);
        for (long c : cents) {
            if (!(loan.state() instanceof Active)) {
                break;
            }
            PaymentApplication result = loan.applyPayment(PaymentId.newId(),
                    new Money(BigDecimal.valueOf(c, 2), EUR), FIRST);
            for (InstallmentAllocation line : result.lines()) {
                principalPaid = principalPaid.plus(line.principal());
            }
            assertThat(loan.outstanding()).isEqualTo(loan.principal().minus(principalPaid));
        }
    }

    @Property(tries = 1000)
    void moneyAdditionIsAssociative(@ForAll long a, @ForAll long b, @ForAll long c) {
        Money x = cents(a), y = cents(b), z = cents(c);
        assertThat(x.plus(y).plus(z)).isEqualTo(x.plus(y.plus(z)));
    }

    private static Money cents(long raw) {
        return new Money(BigDecimal.valueOf(Math.abs(raw % 1_000_000_000_000L), 2), EUR);
    }
}
