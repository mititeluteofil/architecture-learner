package dev.architecturelearner.loanservicing.loan.domain.service;

import org.junit.jupiter.api.DisplayName;
import org.junit.jupiter.api.Test;

import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

@DisplayName("DelinquencyPolicy")
class DelinquencyPolicyTest {

    @Test
    @DisplayName("standard policy is delinquent from 30 days past due")
    void threshold() {
        assertThat(DelinquencyPolicy.standard().isDelinquent(29)).isFalse();
        assertThat(DelinquencyPolicy.standard().isDelinquent(30)).isTrue();
    }

    @Test
    @DisplayName("threshold must be positive")
    void positive_threshold() {
        assertThatThrownBy(() -> new DelinquencyPolicy(0)).isInstanceOf(IllegalArgumentException.class);
    }
}
