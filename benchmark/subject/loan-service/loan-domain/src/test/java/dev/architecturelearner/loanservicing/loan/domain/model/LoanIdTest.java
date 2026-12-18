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
    void loan_id_cannot_be_created_from_a_null_uuid() {
        assertThatThrownBy(() -> new LoanId(null)).isInstanceOf(NullPointerException.class);
    }

    @Test
    @DisplayName("loan id rejects uuid versions other than 7")
    void loan_id_rejects_uuid_versions_outside_the_accepted_policy() {
        assertThatThrownBy(() -> new LoanId(UUID.randomUUID())).isInstanceOf(IllegalArgumentException.class);
        assertThatThrownBy(() -> new LoanId(new UUID(0, 0))).isInstanceOf(IllegalArgumentException.class);
    }

    @Test
    @DisplayName("newId produces distinct ids")
    void newId_produces_distinct_ids() {
        Set<LoanId> ids = new HashSet<>();
        for (int i = 0; i < 1000; i++) {
            ids.add(LoanId.newId());
        }
        assertThat(ids).hasSize(1000);
    }

    @Test
    @DisplayName("newId produces version 7 uuids with a time-ordered timestamp")
    void newId_produces_time_ordered_version_7_uuids() throws InterruptedException {
        List<LoanId> ids = new ArrayList<>();
        for (int i = 0; i < 3; i++) {
            ids.add(LoanId.newId());
            Thread.sleep(2);
        }
        for (LoanId id : ids) {
            assertThat(id.value().version()).isEqualTo(7);
            assertThat(id.value().variant()).isEqualTo(2);
        }
        for (int i = 1; i < ids.size(); i++) {
            assertThat(timestamp(ids.get(i))).isGreaterThan(timestamp(ids.get(i - 1)));
        }
    }

    @Test
    @DisplayName("loan ids wrapping the same uuid are equal with the same hash code")
    void loan_ids_wrapping_the_same_uuid_are_equal_with_the_same_hash_code() {
        UUID uuid = LoanId.newId().value();
        assertThat(new LoanId(uuid)).isEqualTo(new LoanId(uuid));
        assertThat(new LoanId(uuid).hashCode()).isEqualTo(new LoanId(uuid).hashCode());
    }

    @Test
    @DisplayName("loan ids wrapping different uuids are not equal")
    void loan_ids_wrapping_different_uuids_are_not_equal() {
        assertThat(LoanId.newId()).isNotEqualTo(LoanId.newId());
    }

    @Test
    @DisplayName("toString exposes the canonical uuid string")
    void toString_exposes_the_canonical_uuid_string() {
        LoanId id = LoanId.newId();
        assertThat(id.toString()).isEqualTo(id.value().toString());
    }

    private static long timestamp(LoanId id) {
        return id.value().getMostSignificantBits() >>> 16;
    }
}
