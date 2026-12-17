package dev.architecturelearner.loanservicing.loan.domain.error;

import org.junit.jupiter.api.Test;

import static org.assertj.core.api.Assertions.assertThat;

class DomainExceptionTest {

    @Test
    void codesAreStable() {
        assertThat(new CurrencyMismatch("x").code()).isEqualTo("currency-mismatch");
        assertThat(new InvalidAmount("x").code()).isEqualTo("invalid-amount");
        assertThat(new IllegalTransition("DRAFT", "CLOSED").code()).isEqualTo("illegal-transition");
        assertThat(new LoanNotFound("x").code()).isEqualTo("loan-not-found");
    }

    @Test
    void illegalTransitionExposesFromAndTo() {
        IllegalTransition e = new IllegalTransition("DRAFT", "CLOSED");
        assertThat(e.from()).isEqualTo("DRAFT");
        assertThat(e.to()).isEqualTo("CLOSED");
    }

    @Test
    void hierarchyIsSealedWithFourSubtypes() {
        assertThat(DomainException.class.isSealed()).isTrue();
        assertThat(DomainException.class.getPermittedSubclasses()).hasSize(4);
    }
}
