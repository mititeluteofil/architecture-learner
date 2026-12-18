package dev.architecturelearner.loanservicing.payments.bootstrap;

import org.junit.jupiter.api.Test;

import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

class DatabaseUrlEnvironmentPostProcessorTest {

    @Test
    void aPostgresUrlBecomesTheDatasourceProperties() {
        var properties = DatabaseUrlEnvironmentPostProcessor.translate(
            "postgres://payments:s%40cret@db.example:5433/loan?sslmode=require");

        assertThat(properties).containsEntry("spring.datasource.url",
                "jdbc:postgresql://db.example:5433/loan?sslmode=require")
            .containsEntry("spring.datasource.username", "payments")
            .containsEntry("spring.datasource.password", "s@cret");
    }

    @Test
    void aJdbcUrlPassesThroughAndOtherSchemesAreRefused() {
        assertThat(DatabaseUrlEnvironmentPostProcessor.translate("jdbc:postgresql://h/db"))
            .containsOnlyKeys("spring.datasource.url");
        assertThatThrownBy(() -> DatabaseUrlEnvironmentPostProcessor.translate("mysql://h/db"))
            .isInstanceOf(IllegalArgumentException.class);
    }
}
