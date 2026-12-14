package dev.architecturelearner.loanservicing.core.model;

import net.jqwik.api.ForAll;
import net.jqwik.api.Label;
import net.jqwik.api.Property;
import net.jqwik.api.constraints.BigRange;

import java.math.BigDecimal;
import java.util.Currency;

import static org.junit.jupiter.api.Assertions.assertEquals;

@Label("Money properties")
class MoneyPropertiesTest {
    Currency euro = Currency.getInstance("EUR");

    @Property
    @Label("addition is commutative")
    void addition_is_commutative(@ForAll @BigRange(min = "0", max = "1000000") BigDecimal a,
                                 @ForAll @BigRange(min = "0", max = "1000000") BigDecimal b) {
        Money money = new Money(a, euro);
        Money money2 = new Money(b, euro);

        assertEquals(b.add(a), money.add(money2).getAmount());
    }

    @Property
    @Label("addition is associative")
    void addition_is_associative(@ForAll @BigRange(min = "0", max = "1000000") BigDecimal a,
                                 @ForAll @BigRange(min = "0", max = "1000000") BigDecimal b,
                                 @ForAll @BigRange(min = "0", max = "1000000") BigDecimal c) {
//        fail("LEARNER: assert (a + b) + c equals a + (b + c) — watch how per-operation rounding affects this");
        Money money = new Money(a, euro);
        Money money2 = new Money(b, euro);
        Money money3 = new Money(c, euro);

        assertEquals((money.add(money2)).add(money3).getAmount(),
            money.add(money2.add(money3)).getAmount());
    }

    @Property
    @Label("zero is the identity for addition")
    void zero_is_the_identity_for_addition(@ForAll @BigRange(min = "0", max = "1000000") BigDecimal a) {
//        fail("LEARNER: assert a.add(zero) equals a in the same currency");
        Money money = new Money(a, euro);
        Money money0 = new Money(new BigDecimal(0), euro);

        assertEquals(money.getAmount(), money.add(money0).getAmount());
    }

    @Property
    @Label("subtracting what was added restores the original value")
    void subtracting_what_was_added_restores_the_original_value(@ForAll @BigRange(min = "0", max = "1000000") BigDecimal a,
                                                                @ForAll @BigRange(min = "0", max = "1000000") BigDecimal b) {
//        fail("LEARNER: assert a.add(b).subtract(b) equals a");
        Money money = new Money(a, euro);
        Money money2 = new Money(b, euro);

        assertEquals(money.getAmount(), money.add(money2).subtract(money2).getAmount());
    }


    @Property
    @Label("amount always has scale two")
    void amount_always_has_scale_two(@ForAll @BigRange(min = "0", max = "1000000") BigDecimal a) {
//        fail("LEARNER: construct Money from arbitrary-scale input, assert getAmount().scale() == 2 (ADR-0004)");
        Money money = new Money(a, euro);
        assertEquals(2, money.getAmount().scale());
    }

    @Property
    @Label("compareTo is consistent with equals")
    void compareTo_is_consistent_with_equals(@ForAll @BigRange(min = "0", max = "1000000") BigDecimal a,
                                             @ForAll @BigRange(min = "0", max = "1000000") BigDecimal b) {
        Money money = new Money(a, euro);
        Money money2 = new Money(b, euro);

        assertEquals((money.compareTo(money2) == 0),
            (money.equals(money2)));
    }
}
