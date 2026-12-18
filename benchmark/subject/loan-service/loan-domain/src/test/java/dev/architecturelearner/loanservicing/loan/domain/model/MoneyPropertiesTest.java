package dev.architecturelearner.loanservicing.loan.domain.model;

import net.jqwik.api.Arbitraries;
import net.jqwik.api.Arbitrary;
import net.jqwik.api.ForAll;
import net.jqwik.api.Property;
import net.jqwik.api.Provide;

import java.math.BigDecimal;
import java.util.Currency;

import static org.assertj.core.api.Assertions.assertThat;

class MoneyPropertiesTest {

    static final Currency EUR = Currency.getInstance("EUR");

    @Provide
    Arbitrary<Money> amounts() {
        return Arbitraries.longs().between(-1_000_000_000_000L, 1_000_000_000_000L)
                .map(c -> new Money(BigDecimal.valueOf(c, 2), EUR));
    }

    @Property(tries = 1000)
    void addition_is_associative_within_one_currency(@ForAll("amounts") Money a, @ForAll("amounts") Money b,
                                                     @ForAll("amounts") Money c) {
        assertThat(a.plus(b).plus(c)).isEqualTo(a.plus(b.plus(c)));
    }
}
