package dev.architecturelearner.loanservicing.loan.domain.model;

import com.fasterxml.jackson.databind.JsonNode;
import com.fasterxml.jackson.databind.ObjectMapper;
import org.junit.jupiter.api.DisplayName;
import org.junit.jupiter.params.ParameterizedTest;
import org.junit.jupiter.params.provider.MethodSource;

import java.io.IOException;
import java.io.InputStream;
import java.math.BigDecimal;
import java.math.RoundingMode;
import java.util.ArrayList;
import java.util.Currency;
import java.util.List;
import java.util.stream.Stream;

import static org.assertj.core.api.Assertions.assertThat;

/** Drives Money.times from curriculum/vectors/money-rounding.json (scale 2 = EUR, scale 0 = JPY). */
class MoneyRoundingVectorsTest {

    record Vector(String id, String mode, int scale, String input, String expected) {
        @Override
        public String toString() {
            return id;
        }
    }

    static Stream<Vector> vectors() throws IOException {
        try (InputStream in = MoneyRoundingVectorsTest.class.getResourceAsStream("/vectors/money-rounding.json")) {
            assertThat(in).as("money-rounding.json on the test classpath").isNotNull();
            JsonNode cases = new ObjectMapper().readTree(in).get("cases");
            List<Vector> list = new ArrayList<>();
            for (JsonNode c : cases) {
                list.add(new Vector(c.get("id").asText(), c.get("mode").asText(), c.get("scale").asInt(),
                        c.get("input").asText(), c.get("expected").asText()));
            }
            assertThat(list).hasSize(15);
            return list.stream();
        }
    }

    @ParameterizedTest(name = "{0}")
    @MethodSource("vectors")
    @DisplayName("Money.times rounds like the shared vectors")
    void times_matches_vector(Vector v) {
        Currency currency = Currency.getInstance(v.scale() == 0 ? "JPY" : "EUR");
        assertThat(currency.getDefaultFractionDigits()).isEqualTo(v.scale());
        Money one = new Money(BigDecimal.ONE, currency);

        Money result = one.times(new BigDecimal(v.input()), RoundingMode.valueOf(v.mode()));

        assertThat(result.amount()).isEqualTo(new BigDecimal(v.expected()));
        assertThat(result.amount().scale()).isEqualTo(v.scale());
    }
}
