package dev.architecturelearner.loanservicing.loan.domain.model;

import org.junit.jupiter.api.DisplayName;
import org.junit.jupiter.api.Test;

import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

@DisplayName("Term")
class TermTest {

    @Test
    @DisplayName("accepts 1 and 360 months")
    void accepts_the_bounds() {
        assertThat(new Term(1).months()).isEqualTo(1);
        assertThat(new Term(360).months()).isEqualTo(360);
    }

    @Test
    @DisplayName("rejects 0, negative and above 360")
    void rejects_out_of_range() {
        assertThatThrownBy(() -> new Term(0)).isInstanceOf(IllegalArgumentException.class);
        assertThatThrownBy(() -> new Term(-1)).isInstanceOf(IllegalArgumentException.class);
        assertThatThrownBy(() -> new Term(361)).isInstanceOf(IllegalArgumentException.class);
    }
}
