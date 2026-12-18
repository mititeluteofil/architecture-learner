package dev.architecturelearner.loanservicing.core.model;

import com.fasterxml.uuid.Generators;
import dev.architecturelearner.loanservicing.core.model.exceptions.InvalidOperationException;
import org.junit.jupiter.api.DisplayName;
import org.junit.jupiter.api.Test;

import java.util.*;

import static org.junit.jupiter.api.Assertions.*;

@DisplayName("LoanId value object")
class LoanIdTest {

    @Test
    @DisplayName("loan id cannot be created from a null uuid")
    void loan_id_cannot_be_created_from_a_null_uuid() {
//        fail("LEARNER: new LoanId(null), assert NullPointerException");
        assertThrows(NullPointerException.class, () -> new LoanId(null));
    }

    @Test
    @DisplayName("loan id rejects uuid versions outside the accepted policy")
    void loan_id_rejects_uuid_versions_outside_the_accepted_policy() {
//        fail("LEARNER: decide accepted UUID version(s) in ADR-0002, then assert e.g. a v4 / nil UUID is accepted or rejected");
        UUID toBeRejected = Generators.defaultTimeBasedGenerator().generate();
        assertThrows(InvalidOperationException.class, () -> new LoanId(toBeRejected));
    }

    @Test
    @DisplayName("random produces distinct ids")
    void random_produces_distinct_ids() {
//        fail("LEARNER: generate several LoanId.random() values, assert they are all distinct");
        LoanId l1 = LoanId.random();
        LoanId l2 = LoanId.random();
        LoanId l3 = LoanId.random();
        assertNotEquals(l1, l2);
        assertNotEquals(l2, l3);
        assertNotEquals(l1, l3);
    }

    @Test
    @DisplayName("random produces time ordered version 7 uuids")
    void random_produces_time_ordered_version_7_uuids() {
//        fail("LEARNER: assert LoanId.random().getValue().version() matches the generator choice and successive ids sort by time");
        LoanId l1 = LoanId.random();
        LoanId l2 = LoanId.random();
        LoanId l3 = LoanId.random();
        assertEquals(7, l1.getValue().version());
        assertEquals(7, l2.getValue().version());
        assertEquals(7, l3.getValue().version());


        List<UUID> loanIdList = Arrays.asList(l1.getValue(),l3.getValue(),l2.getValue());
        loanIdList.sort(Comparator.naturalOrder());
        assertEquals(loanIdList.get(0).getMostSignificantBits() >> 16, l1.getValue().getMostSignificantBits() >> 16);
        assertEquals(loanIdList.get(1).getMostSignificantBits() >> 16, l2.getValue().getMostSignificantBits() >> 16);
        assertEquals(loanIdList.get(2).getMostSignificantBits() >> 16, l3.getValue().getMostSignificantBits() >> 16);
    }

    @Test
    @DisplayName("loan ids wrapping the same uuid are equal with the same hash code")
    void loan_ids_wrapping_the_same_uuid_are_equal_with_the_same_hash_code() {
        //        fail("LEARNER: wrap one UUID twice, assert equals and hashCode contract");
        UUID uid = Generators.timeBasedEpochGenerator().generate();
        LoanId l1 = new LoanId(uid);
        LoanId l2 = new LoanId(uid);
        assertEquals(l1, l2);
        assertEquals(l1.hashCode(), l2.hashCode());
    }

    @Test
    @DisplayName("loan ids wrapping different uuids are not equal")
    void loan_ids_wrapping_different_uuids_are_not_equal() {
//        fail("LEARNER: wrap two different UUIDs, assert not equal");
        LoanId l1 = new LoanId(Generators.timeBasedEpochGenerator().generate());
        LoanId l2 = new LoanId(Generators.timeBasedEpochGenerator().generate());
        assertNotEquals(l1, l2);
        assertNotEquals(l1.hashCode(), l2.hashCode());
    }

    @Test
    @DisplayName("toString exposes the canonical uuid string")
    void toString_exposes_the_canonical_uuid_string() {
//        fail("LEARNER: assert toString equals the wrapped UUID's toString");
        UUID uid = Generators.timeBasedEpochGenerator().generate();
        LoanId l1 = new LoanId(uid);

        assertEquals(uid.toString() ,l1.toString());
    }
}
