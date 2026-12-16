package dev.architecturelearner.loanservicing.loan.domain.error;

import org.junit.jupiter.api.DisplayName;
import org.junit.jupiter.api.Test;

import java.util.Currency;
import java.util.UUID;

import static org.assertj.core.api.Assertions.assertThat;

@DisplayName("DomainException hierarchy")
class DomainExceptionTest {

    @Test
    @DisplayName("DomainException is sealed with exactly four subtypes")
    void sealed_with_four_subtypes() {
        assertThat(DomainException.class.isSealed()).isTrue();
        assertThat(DomainException.class.getPermittedSubclasses())
                .containsExactlyInAnyOrder(CurrencyMismatch.class, IllegalTransition.class,
                        InvalidAmount.class, LoanNotFound.class);
    }

    @Test
    @DisplayName("each subtype has its stable code")
    void stable_codes() {
        Currency eur = Currency.getInstance("EUR");
        Currency usd = Currency.getInstance("USD");
        assertThat(new CurrencyMismatch(eur, usd).code()).isEqualTo("currency-mismatch");
        assertThat(new IllegalTransition("Draft", "Closed").code()).isEqualTo("illegal-transition");
        assertThat(new InvalidAmount("x").code()).isEqualTo("invalid-amount");
        assertThat(new LoanNotFound(UUID.randomUUID()).code()).isEqualTo("loan-not-found");
    }

    @Test
    @DisplayName("subtypes carry their data and are unchecked")
    void carry_data() {
        IllegalTransition t = new IllegalTransition("Draft", "Closed");
        assertThat(t.from()).isEqualTo("Draft");
        assertThat(t.to()).isEqualTo("Closed");
        assertThat(t.getMessage()).contains("Draft").contains("Closed");
        assertThat(t).isInstanceOf(RuntimeException.class);

        UUID id = UUID.randomUUID();
        assertThat(new LoanNotFound(id).loanId()).isEqualTo(id);
        CurrencyMismatch m = new CurrencyMismatch(Currency.getInstance("EUR"), Currency.getInstance("USD"));
        assertThat(m.expected().getCurrencyCode()).isEqualTo("EUR");
        assertThat(m.actual().getCurrencyCode()).isEqualTo("USD");
    }
}
