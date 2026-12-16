package dev.architecturelearner.loanservicing.loan.domain.model;

import org.junit.jupiter.api.DisplayName;
import org.junit.jupiter.api.Test;
import org.junit.jupiter.params.ParameterizedTest;
import org.junit.jupiter.params.provider.MethodSource;

import java.io.IOException;
import java.math.BigDecimal;
import java.math.RoundingMode;
import java.nio.file.Files;
import java.nio.file.Path;
import java.util.ArrayList;
import java.util.Currency;
import java.util.List;
import java.util.regex.Matcher;
import java.util.regex.Pattern;

import static org.assertj.core.api.Assertions.assertThat;

@DisplayName("Money.times against curriculum/vectors/money-rounding.json")
class MoneyRoundingVectorsTest {

    record Vector(String id, RoundingMode mode, int scale, String input, String expected) {
        @Override
        public String toString() {
            return id;
        }
    }

    private static final Pattern CASE = Pattern.compile(
        "\"id\"\\s*:\\s*\"([^\"]+)\"\\s*,\\s*\"op\"\\s*:\\s*\"round\"\\s*,\\s*\"mode\"\\s*:\\s*\"([^\"]+)\"\\s*,"
            + "\\s*\"scale\"\\s*:\\s*(\\d+)\\s*,\\s*\"input\"\\s*:\\s*\"([^\"]+)\"\\s*,\\s*\"expected\"\\s*:\\s*\"([^\"]+)\"");

    static List<Vector> vectors() throws IOException {
        Path file = Path.of(System.getProperty("vectors.dir", "../../curriculum/vectors"), "money-rounding.json");
        Matcher m = CASE.matcher(Files.readString(file));
        List<Vector> result = new ArrayList<>();
        while (m.find()) {
            result.add(new Vector(m.group(1), RoundingMode.valueOf(m.group(2)),
                Integer.parseInt(m.group(3)), m.group(4), m.group(5)));
        }
        return result;
    }

    @Test
    @DisplayName("all 15 cases are loaded")
    void loads_all_cases() throws IOException {
        assertThat(vectors()).hasSize(15);
    }

    @ParameterizedTest(name = "{0}")
    @MethodSource("vectors")
    void rounds_as_expected(Vector v) {
        Currency currency = Currency.getInstance(v.scale() == 2 ? "EUR" : "JPY");
        Money one = new Money(BigDecimal.ONE, currency);
        Money rounded = one.times(new BigDecimal(v.input()), v.mode());
        assertThat(rounded.amount()).isEqualByComparingTo(new BigDecimal(v.expected()));
    }
}
