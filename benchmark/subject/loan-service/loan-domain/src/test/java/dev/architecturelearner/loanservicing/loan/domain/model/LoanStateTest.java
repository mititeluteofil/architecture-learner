package dev.architecturelearner.loanservicing.loan.domain.model;

import org.junit.jupiter.api.DisplayName;
import org.junit.jupiter.api.Test;

import java.time.LocalDate;

import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

@DisplayName("LoanState hierarchy")
class LoanStateTest {

    LocalDate day = LocalDate.of(2025, 1, 15);

    @Test
    @DisplayName("LoanState permits exactly the five states")
    void permits_exactly_five_states() {
        assertThat(LoanState.class.isSealed()).isTrue();
        assertThat(LoanState.class.getPermittedSubclasses())
                .containsExactlyInAnyOrder(Draft.class, Active.class, Delinquent.class, PaidInFull.class, Closed.class);
    }

    @Test
    @DisplayName("stateName is the simple type name")
    void state_name() {
        assertThat(new Draft().stateName()).isEqualTo("Draft");
        assertThat(new Delinquent(day, 3).stateName()).isEqualTo("Delinquent");
    }

    @Test
    @DisplayName("states reject null dates")
    void null_dates_rejected() {
        assertThatThrownBy(() -> new Active(null)).isInstanceOf(NullPointerException.class);
        assertThatThrownBy(() -> new Delinquent(null, 1)).isInstanceOf(NullPointerException.class);
        assertThatThrownBy(() -> new PaidInFull(null)).isInstanceOf(NullPointerException.class);
        assertThatThrownBy(() -> new Closed(null)).isInstanceOf(NullPointerException.class);
    }

    @Test
    @DisplayName("delinquent requires at least one day past due")
    void days_past_due_positive() {
        assertThatThrownBy(() -> new Delinquent(day, 0)).isInstanceOf(IllegalArgumentException.class);
        assertThatThrownBy(() -> new Delinquent(day, -5)).isInstanceOf(IllegalArgumentException.class);
        assertThat(new Delinquent(day, 1).daysPastDue()).isEqualTo(1);
    }
}
