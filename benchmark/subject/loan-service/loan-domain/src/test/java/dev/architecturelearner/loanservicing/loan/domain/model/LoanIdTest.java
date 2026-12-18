package dev.architecturelearner.loanservicing.loan.domain.model;

import org.junit.jupiter.api.Test;

import java.util.HashSet;
import java.util.Set;
import java.util.UUID;

import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

class LoanIdTest {

    @Test
    void rejectsNull() {
        assertThatThrownBy(() -> new LoanId(null)).isInstanceOf(NullPointerException.class);
    }

    @Test
    void rejectsNonV7() {
        assertThatThrownBy(() -> new LoanId(UUID.randomUUID())).isInstanceOf(IllegalArgumentException.class);
        assertThatThrownBy(() -> new LoanId(new UUID(0, 0))).isInstanceOf(IllegalArgumentException.class);
    }

    @Test
    void newIdProducesDistinctV7Ids() {
        Set<LoanId> ids = new HashSet<>();
        for (int i = 0; i < 1000; i++) {
            LoanId id = LoanId.newId();
            assertThat(id.value().version()).isEqualTo(7);
            assertThat(id.value().variant()).isEqualTo(2);
            ids.add(id);
        }
        assertThat(ids).hasSize(1000);
    }

    @Test
    void newIdIsTimeOrdered() throws InterruptedException {
        LoanId first = LoanId.newId();
        Thread.sleep(5);
        LoanId second = LoanId.newId();
        assertThat(second.value().getMostSignificantBits() >>> 16)
                .isGreaterThan(first.value().getMostSignificantBits() >>> 16);
    }

    @Test
    void equalityByUuid() {
        UUID uuid = LoanId.newId().value();
        assertThat(new LoanId(uuid)).isEqualTo(new LoanId(uuid)).hasSameHashCodeAs(new LoanId(uuid));
        assertThat(LoanId.newId()).isNotEqualTo(LoanId.newId());
    }

    @Test
    void toStringIsUuidString() {
        LoanId id = LoanId.newId();
        assertThat(id.toString()).isEqualTo(id.value().toString());
    }
}
