package dev.architecturelearner.loanservicing.loan.domain.model;

import org.junit.jupiter.api.Test;

import java.math.BigDecimal;
import java.time.LocalDate;
import java.util.Currency;
import java.util.UUID;

import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

class LoanReconstituteTest {

    private static final Currency EUR = Currency.getInstance("EUR");
    private static final Currency USD = Currency.getInstance("USD");

    private static Loan original() {
        return Loan.originate(LoanId.newId(), new BorrowerId(UUID.randomUUID()),
                new Money(new BigDecimal("1200.00"), EUR), new InterestRate(new BigDecimal("6")), new Term(12),
                LocalDate.of(2026, 2, 1));
    }

    @Test
    void rebuildsTheLoanWithItsStateAndVersionAndRecordsNoEvents() {
        Loan original = original();
        LoanState state = new Delinquent(LocalDate.of(2026, 3, 5), 34);

        Loan loan = Loan.reconstitute(original.id(), original.borrower(), original.principal(), original.rate(),
                original.term(), original.schedule(), state, 7);

        assertThat(loan).isEqualTo(original);
        assertThat(loan.state()).isEqualTo(state);
        assertThat(loan.version()).isEqualTo(7);
        assertThat(loan.schedule()).isEqualTo(original.schedule());
        assertThat(loan.pullEvents()).isEmpty();
    }

    @Test
    void aReconstitutedLoanKeepsWorkingLikeAnyOther() {
        Loan original = original();
        Loan loan = Loan.reconstitute(original.id(), original.borrower(), original.principal(), original.rate(),
                original.term(), original.schedule(), new Draft(), 1);

        loan.activate(LocalDate.of(2026, 1, 15));

        assertThat(loan.state()).isEqualTo(new Active(LocalDate.of(2026, 1, 15)));
        assertThat(loan.pullEvents()).hasSize(1);
    }

    @Test
    void rejectsANegativeVersion() {
        Loan original = original();
        assertThatThrownBy(() -> Loan.reconstitute(original.id(), original.borrower(), original.principal(),
                original.rate(), original.term(), original.schedule(), new Draft(), -1))
                .isInstanceOf(IllegalArgumentException.class);
    }

    @Test
    void rejectsAScheduleInAnotherCurrency() {
        Loan original = original();
        Money usd = new Money(new BigDecimal("1200.00"), USD);
        assertThatThrownBy(() -> Loan.reconstitute(original.id(), original.borrower(), usd, original.rate(),
                original.term(), original.schedule(), new Draft(), 1))
                .isInstanceOf(IllegalArgumentException.class);
    }

    @Test
    void rejectsMissingParts() {
        Loan original = original();
        assertThatThrownBy(() -> Loan.reconstitute(original.id(), original.borrower(), original.principal(),
                original.rate(), original.term(), original.schedule(), null, 1))
                .isInstanceOf(NullPointerException.class);
    }
}
