package dev.architecturelearner.loanservicing.loan.bootstrap;

import org.junit.jupiter.api.Test;
import org.springframework.mock.env.MockEnvironment;

import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

class DatabaseUrlEnvironmentPostProcessorTest {

    @Test
    void translatesAPostgresUrlIntoDatasourceProperties() {
        var properties = DatabaseUrlEnvironmentPostProcessor.translate("postgres://loan:s3cret@db.internal:5433/loandb");

        assertThat(properties).containsEntry("spring.datasource.url", "jdbc:postgresql://db.internal:5433/loandb")
            .containsEntry("spring.datasource.username", "loan")
            .containsEntry("spring.datasource.password", "s3cret");
    }

    @Test
    void keepsQueryParametersAndDecodesCredentials() {
        var properties = DatabaseUrlEnvironmentPostProcessor
            .translate("postgresql://us%40er:p%3Ass@host/db?sslmode=require");

        assertThat(properties).containsEntry("spring.datasource.url", "jdbc:postgresql://host/db?sslmode=require")
            .containsEntry("spring.datasource.username", "us@er")
            .containsEntry("spring.datasource.password", "p:ss");
    }

    @Test
    void omitsCredentialsWhenTheUrlHasNone() {
        var properties = DatabaseUrlEnvironmentPostProcessor.translate("postgres://host:5432/db");

        assertThat(properties).containsOnlyKeys("spring.datasource.url");
    }

    @Test
    void passesAJdbcUrlThrough() {
        var properties = DatabaseUrlEnvironmentPostProcessor.translate("jdbc:postgresql://h/db");

        assertThat(properties).containsOnly(java.util.Map.entry("spring.datasource.url", "jdbc:postgresql://h/db"));
    }

    @Test
    void rejectsOtherSchemes() {
        assertThatThrownBy(() -> DatabaseUrlEnvironmentPostProcessor.translate("mysql://h/db"))
            .isInstanceOf(IllegalArgumentException.class);
    }

    @Test
    void theEnvironmentPostProcessorOnlyActsWhenDatabaseUrlIsSet() {
        var processor = new DatabaseUrlEnvironmentPostProcessor();
        var without = new MockEnvironment();
        processor.postProcessEnvironment(without, null);
        assertThat(without.getPropertySources().contains(DatabaseUrlEnvironmentPostProcessor.SOURCE_NAME)).isFalse();

        var with = new MockEnvironment().withProperty("DATABASE_URL", "postgres://u:p@h/db");
        processor.postProcessEnvironment(with, null);
        assertThat(with.getProperty("spring.datasource.url")).isEqualTo("jdbc:postgresql://h/db");
    }
}
