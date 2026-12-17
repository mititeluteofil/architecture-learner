package dev.architecturelearner.loanservicing.loan.domain.model;

import dev.architecturelearner.loanservicing.loan.domain.error.CurrencyMismatch;
import dev.architecturelearner.loanservicing.loan.domain.error.IllegalTransition;
import dev.architecturelearner.loanservicing.loan.domain.error.InvalidAmount;
import org.junit.jupiter.api.Test;

import java.math.BigDecimal;
import java.time.LocalDate;
import java.util.Currency;
import java.util.UUID;

import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

class LoanTest {

    static final Currency EUR = Currency.getInstance("EUR");
    static final LocalDate D1 = LocalDate.of(2025, 1, 10);
    static final LocalDate D2 = LocalDate.of(2025, 2, 10);

    static Money eur(String v) {
        return new Money(new BigDecimal(v), EUR);
    }

    static Loan draft() {
        return Loan.draft(LoanId.newId(), new BorrowerId(UUID.randomUUID()), eur("100.00"));
    }

    @Test
    void draftHoldsMandatoryFields() {
        LoanId id = LoanId.newId();
        BorrowerId b = new BorrowerId(UUID.randomUUID());
        Loan loan = Loan.draft(id, b, eur("100"));
        assertThat(loan.id()).isEqualTo(id);
        assertThat(loan.borrower()).isEqualTo(b);
        assertThat(loan.principal()).isEqualTo(eur("100.00"));
        assertThat(loan.outstanding()).isEqualTo(eur("100.00"));
        assertThat(loan.state()).isEqualTo(new Draft());
    }

    @Test
    void draftRejectsMissingFieldsAndZeroPrincipal() {
        BorrowerId b = new BorrowerId(UUID.randomUUID());
        assertThatThrownBy(() -> Loan.draft(null, b, eur("1"))).isInstanceOf(NullPointerException.class);
        assertThatThrownBy(() -> Loan.draft(LoanId.newId(), null, eur("1"))).isInstanceOf(NullPointerException.class);
        assertThatThrownBy(() -> Loan.draft(LoanId.newId(), b, null)).isInstanceOf(NullPointerException.class);
        assertThatThrownBy(() -> Loan.draft(LoanId.newId(), b, Money.zero(EUR))).isInstanceOf(InvalidAmount.class);
    }

    @Test
    void commandsReturnNewInstancesAndLeaveOriginalUntouched() {
        Loan draft = draft();
        Loan active = draft.activate(D1);
        assertThat(active).isNotSameAs(draft);
        assertThat(draft.state()).isEqualTo(new Draft());
        assertThat(active.state()).isEqualTo(new Active(D1));
    }

    @Test
    void equalityIsById() {
        Loan draft = draft();
        assertThat(draft.activate(D1)).isEqualTo(draft).hasSameHashCodeAs(draft);
        assertThat(draft()).isNotEqualTo(draft);
    }

    @Test
    void partPaymentKeepsActive() {
        Loan loan = draft().activate(D1).applyPayment(eur("40.00"), D2);
        assertThat(loan.state()).isEqualTo(new Active(D1));
        assertThat(loan.outstanding()).isEqualTo(eur("60.00"));
    }

    @Test
    void fullPaymentMovesToPaidInFull() {
        Loan loan = draft().activate(D1).applyPayment(eur("100.00"), D2);
        assertThat(loan.state()).isEqualTo(new PaidInFull(D2));
        assertThat(loan.outstanding().isZero()).isTrue();
    }

    @Test
    void paymentsAccumulate() {
        Loan loan = draft().activate(D1).applyPayment(eur("40"), D1).applyPayment(eur("60"), D2);
        assertThat(loan.state()).isEqualTo(new PaidInFull(D2));
    }

    @Test
    void zeroAndOverPaymentsAreInvalidAmount() {
        Loan active = draft().activate(D1);
        assertThatThrownBy(() -> active.applyPayment(Money.zero(EUR), D2)).isInstanceOf(InvalidAmount.class);
        assertThatThrownBy(() -> active.applyPayment(eur("100.01"), D2)).isInstanceOf(InvalidAmount.class);
    }

    @Test
    void paymentInOtherCurrencyIsCurrencyMismatch() {
        Loan active = draft().activate(D1);
        Money usd = new Money(BigDecimal.ONE, Currency.getInstance("USD"));
        assertThatThrownBy(() -> active.applyPayment(usd, D2)).isInstanceOf(CurrencyMismatch.class);
    }

    @Test
    void partPaymentOnDelinquentStaysDelinquentUntilCured() {
        Loan delinquent = draft().activate(D1).markDelinquent(D2, 5);
        Loan paid = delinquent.applyPayment(eur("10"), D2);
        assertThat(paid.state()).isEqualTo(new Delinquent(D2, 5));
        assertThat(paid.cure(D2).state()).isEqualTo(new Active(D2));
    }

    @Test
    void fullPaymentOnDelinquentMovesToPaidInFull() {
        Loan loan = draft().activate(D1).markDelinquent(D2, 5).applyPayment(eur("100"), D2);
        assertThat(loan.state()).isEqualTo(new PaidInFull(D2));
    }

    @Test
    void paidInFullCannotBecomeDelinquent() {
        Loan paid = draft().activate(D1).applyPayment(eur("100"), D2);
        assertThatThrownBy(() -> paid.markDelinquent(D2, 1)).isInstanceOf(IllegalTransition.class);
    }

    @Test
    void delinquentCannotCloseDirectly() {
        Loan delinquent = draft().activate(D1).markDelinquent(D2, 1);
        assertThatThrownBy(() -> delinquent.close(D2)).isInstanceOf(IllegalTransition.class);
    }

    @Test
    void closeFromPaidInFull() {
        Loan closed = draft().activate(D1).applyPayment(eur("100"), D1).close(D2);
        assertThat(closed.state()).isEqualTo(new Closed(D2));
        assertThatThrownBy(() -> closed.activate(D2)).isInstanceOf(IllegalTransition.class);
    }

    @Test
    void illegalTransitionCarriesFromAndTo() {
        assertThatThrownBy(() -> draft().close(D1))
                .isInstanceOfSatisfying(IllegalTransition.class, e -> {
                    assertThat(e.from()).isEqualTo("DRAFT");
                    assertThat(e.to()).isEqualTo("CLOSED");
                });
    }

    @Test
    void invalidArgumentsThrowIllegalArgument() {
        Loan active = draft().activate(D2);
        assertThatThrownBy(() -> active.markDelinquent(D2, 0)).isInstanceOf(IllegalArgumentException.class);
        assertThatThrownBy(() -> active.markDelinquent(D1, 1)).isInstanceOf(IllegalArgumentException.class);
        assertThatThrownBy(() -> active.applyPayment(eur("1"), D1)).isInstanceOf(IllegalArgumentException.class);
        Loan delinquent = active.markDelinquent(D2, 3);
        assertThatThrownBy(() -> delinquent.cure(D1)).isInstanceOf(IllegalArgumentException.class);
        Loan paid = active.applyPayment(eur("100"), D2);
        assertThatThrownBy(() -> paid.close(D1)).isInstanceOf(IllegalArgumentException.class);
    }
}
