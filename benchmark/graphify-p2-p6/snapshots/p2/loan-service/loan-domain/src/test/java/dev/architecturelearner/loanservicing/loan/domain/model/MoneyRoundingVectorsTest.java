package dev.architecturelearner.loanservicing.loan.domain.model;

import com.fasterxml.jackson.databind.JsonNode;
import com.fasterxml.jackson.databind.ObjectMapper;
import org.junit.jupiter.api.DynamicTest;
import org.junit.jupiter.api.TestFactory;

import java.io.File;
import java.io.IOException;
import java.math.BigDecimal;
import java.math.RoundingMode;
import java.util.ArrayList;
import java.util.Currency;
import java.util.List;

import static org.assertj.core.api.Assertions.assertThat;

class MoneyRoundingVectorsTest {

    @TestFactory
    List<DynamicTest> vectors() throws IOException {
        File file = new File(System.getProperty("vectors.dir"), "money-rounding.json");
        JsonNode rows = new ObjectMapper().readTree(file);
        assertThat(rows.size()).isGreaterThan(0);
        List<DynamicTest> tests = new ArrayList<>();
        for (JsonNode row : rows) {
            String name = row.toString();
            tests.add(DynamicTest.dynamicTest(name, () -> {
                Currency c = Currency.getInstance(row.get("currency").asText());
                Money in = new Money(new BigDecimal(row.get("amount").asText()), c);
                Money result = in.times(new BigDecimal(row.get("factor").asText()),
                        RoundingMode.valueOf(row.get("mode").asText()));
                assertThat(result).isEqualTo(new Money(new BigDecimal(row.get("expected").asText()), c));
                assertThat(result.amount().toPlainString()).isEqualTo(row.get("expected").asText());
            }));
        }
        return tests;
    }
}
