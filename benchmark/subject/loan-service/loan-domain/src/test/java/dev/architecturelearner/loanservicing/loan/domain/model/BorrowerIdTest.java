package dev.architecturelearner.loanservicing.loan.domain.model;

import org.junit.jupiter.api.DisplayName;
import org.junit.jupiter.api.Test;

import java.util.UUID;

import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

@DisplayName("BorrowerId value object")
class BorrowerIdTest {

    @Test
    @DisplayName("borrower id cannot be created from a null uuid")
    void null_is_rejected() {
        assertThatThrownBy(() -> new BorrowerId(null)).isInstanceOf(NullPointerException.class);
    }

    @Test
    @DisplayName("any uuid version is accepted and equality is by value")
    void equality_is_by_value() {
        UUID uuid = UUID.randomUUID();
        assertThat(new BorrowerId(uuid)).isEqualTo(new BorrowerId(uuid));
        assertThat(new BorrowerId(uuid)).isNotEqualTo(new BorrowerId(UUID.randomUUID()));
        assertThat(new BorrowerId(uuid).toString()).isEqualTo(uuid.toString());
    }
}
