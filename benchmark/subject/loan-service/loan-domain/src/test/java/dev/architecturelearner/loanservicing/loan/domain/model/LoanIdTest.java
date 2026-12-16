package dev.architecturelearner.loanservicing.loan.domain.model;

import org.junit.jupiter.api.DisplayName;
import org.junit.jupiter.api.Test;

import java.util.ArrayList;
import java.util.HashSet;
import java.util.List;
import java.util.Set;
import java.util.UUID;

import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

@DisplayName("LoanId value object")
class LoanIdTest {

    @Test
    @DisplayName("loan id cannot be created from a null uuid")
    void null_uuid_rejected() {
        assertThatThrownBy(() -> new LoanId(null)).isInstanceOf(NullPointerException.class);
    }

    @Test
    @DisplayName("loan id rejects uuid versions other than 7")
    void non_v7_rejected() {
        assertThatThrownBy(() -> new LoanId(UUID.randomUUID())).isInstanceOf(IllegalArgumentException.class);
        assertThatThrownBy(() -> new LoanId(new UUID(0, 0))).isInstanceOf(IllegalArgumentException.class);
    }

    @Test
    @DisplayName("newId produces distinct version 7 ids")
    void new_id_distinct_v7() {
        Set<LoanId> ids = new HashSet<>();
        for (int i = 0; i < 100; i++) {
            LoanId id = LoanId.newId();
            assertThat(id.value().version()).isEqualTo(7);
            assertThat(id.value().variant()).isEqualTo(2);
            ids.add(id);
        }
        assertThat(ids).hasSize(100);
    }

    @Test
    @DisplayName("newId ids carry a non-decreasing millisecond timestamp prefix")
    void time_ordered() throws InterruptedException {
        List<Long> prefixes = new ArrayList<>();
        for (int i = 0; i < 3; i++) {
            prefixes.add(LoanId.newId().value().getMostSignificantBits() >>> 16);
            Thread.sleep(2);
        }
        assertThat(prefixes).isSorted();
        assertThat(prefixes.get(0)).isLessThan(prefixes.get(2));
    }

    @Test
    @DisplayName("loan ids wrapping the same uuid are equal; different uuids are not")
    void equality() {
        UUID uuid = LoanId.newId().value();
        assertThat(new LoanId(uuid)).isEqualTo(new LoanId(uuid)).hasSameHashCodeAs(new LoanId(uuid));
        assertThat(LoanId.newId()).isNotEqualTo(LoanId.newId());
    }

    @Test
    @DisplayName("toString exposes the canonical uuid string")
    void to_string() {
        LoanId id = LoanId.newId();
        assertThat(id.toString()).isEqualTo(id.value().toString());
    }
}
