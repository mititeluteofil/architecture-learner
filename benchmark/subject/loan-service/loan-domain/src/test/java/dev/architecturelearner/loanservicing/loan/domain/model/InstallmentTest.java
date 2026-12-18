package dev.architecturelearner.loanservicing.loan.domain.model;

import dev.architecturelearner.loanservicing.loan.domain.error.CurrencyMismatch;
import org.junit.jupiter.api.DisplayName;
import org.junit.jupiter.api.Test;

import java.math.BigDecimal;
import java.time.LocalDate;
import java.util.Currency;

import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

@DisplayName("Installment")
class InstallmentTest {

    static final Currency EUR = Currency.getInstance("EUR");
    static final Currency USD = Currency.getInstance("USD");
    static final LocalDate DUE = LocalDate.of(2025, 2, 10);

    static Money eur(String a) {
        return new Money(new BigDecimal(a), EUR);
    }

    static Installment installment(String pDue, String iDue, String pPaid, String iPaid) {
        return new Installment(1, DUE, eur(pDue), eur(iDue), eur(pPaid), eur(iPaid));
    }

    @Test
    @DisplayName("a new installment is unsettled and a fully paid one is settled")
    void settled_only_when_everything_is_paid() {
        assertThat(Installment.due(1, DUE, eur("10"), eur("1")).isSettled()).isFalse();
        assertThat(installment("10", "1", "10", "0").isSettled()).isFalse();
        assertThat(installment("10", "1", "10", "1").isSettled()).isTrue();
    }

    @Test
    @DisplayName("an installment with nothing due is settled")
    void zero_due_is_settled() {
        assertThat(Installment.due(1, DUE, eur("0"), eur("0")).isSettled()).isTrue();
    }

    @Test
    @DisplayName("paid amounts must be between zero and what is due")
    void paid_within_due() {
        assertThatThrownBy(() -> installment("10", "1", "10.01", "0")).isInstanceOf(IllegalArgumentException.class);
        assertThatThrownBy(() -> installment("10", "1", "0", "1.01")).isInstanceOf(IllegalArgumentException.class);
        assertThatThrownBy(() -> installment("10", "1", "-0.01", "0")).isInstanceOf(IllegalArgumentException.class);
        assertThatThrownBy(() -> installment("-1", "1", "0", "0")).isInstanceOf(IllegalArgumentException.class);
    }

    @Test
    @DisplayName("all amounts share one currency")
    void one_currency() {
        Money usd = new Money(BigDecimal.ZERO, USD);
        assertThatThrownBy(() -> new Installment(1, DUE, eur("10"), eur("1"), usd, usd))
                .isInstanceOf(CurrencyMismatch.class);
    }

    @Test
    @DisplayName("number must be positive and the date present")
    void number_and_date() {
        assertThatThrownBy(() -> Installment.due(0, DUE, eur("1"), eur("0"))).isInstanceOf(IllegalArgumentException.class);
        assertThatThrownBy(() -> Installment.due(1, null, eur("1"), eur("0"))).isInstanceOf(NullPointerException.class);
    }
}
