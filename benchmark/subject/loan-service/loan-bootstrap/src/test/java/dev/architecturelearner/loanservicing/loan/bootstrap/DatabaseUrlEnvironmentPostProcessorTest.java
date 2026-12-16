package dev.architecturelearner.loanservicing.loan.bootstrap;

import org.junit.jupiter.api.Test;
import org.springframework.boot.SpringApplication;
import org.springframework.mock.env.MockEnvironment;

import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

/** ADR-0016: DATABASE_URL in the contract's form becomes Spring datasource settings. */
class DatabaseUrlEnvironmentPostProcessorTest {

    private final DatabaseUrlEnvironmentPostProcessor processor = new DatabaseUrlEnvironmentPostProcessor();

    @Test
    void theContractsExampleBecomesAJdbcUrlWithCredentials() {
        var properties = DatabaseUrlEnvironmentPostProcessor.translate(
                "postgres://loan_user:loan_pass@postgres:5432/loan_servicing");

        assertThat(properties).containsEntry("spring.datasource.url", "jdbc:postgresql://postgres:5432/loan_servicing")
                .containsEntry("spring.datasource.username", "loan_user")
                .containsEntry("spring.datasource.password", "loan_pass");
    }

    @Test
    void thePortDefaultsTo5432AndThePostgresqlSchemeIsAccepted() {
        var properties = DatabaseUrlEnvironmentPostProcessor.translate("postgresql://u:p@db.internal/loans");

        assertThat(properties).containsEntry("spring.datasource.url", "jdbc:postgresql://db.internal:5432/loans");
    }

    @Test
    void queryParametersAreKept() {
        var properties = DatabaseUrlEnvironmentPostProcessor.translate("postgres://u:p@h:6543/d?sslmode=require");

        assertThat(properties).containsEntry("spring.datasource.url", "jdbc:postgresql://h:6543/d?sslmode=require");
    }

    @Test
    void percentEncodedCredentialsAreDecodedAndAPlusStaysAPlus() {
        var properties = DatabaseUrlEnvironmentPostProcessor.translate("postgres://us%40er:p%3Ass+w%2Fd@h/d");

        assertThat(properties).containsEntry("spring.datasource.username", "us@er")
                .containsEntry("spring.datasource.password", "p:ss+w/d");
    }

    @Test
    void credentialsAreOptional() {
        var properties = DatabaseUrlEnvironmentPostProcessor.translate("postgres://h/d");

        assertThat(properties).containsOnlyKeys("spring.datasource.url");
    }

    @Test
    void aUserWithoutAPasswordSetsOnlyTheUsername() {
        var properties = DatabaseUrlEnvironmentPostProcessor.translate("postgres://alice@h/d");

        assertThat(properties).containsEntry("spring.datasource.username", "alice")
                .doesNotContainKey("spring.datasource.password");
    }

    @Test
    void otherSchemesAndMissingHostsAreRejected() {
        assertThatThrownBy(() -> DatabaseUrlEnvironmentPostProcessor.translate("mysql://u:p@h/d"))
                .isInstanceOf(IllegalArgumentException.class);
        assertThatThrownBy(() -> DatabaseUrlEnvironmentPostProcessor.translate("postgres:///d"))
                .isInstanceOf(IllegalArgumentException.class);
        assertThatThrownBy(() -> DatabaseUrlEnvironmentPostProcessor.translate("not a url"))
                .isInstanceOf(IllegalArgumentException.class);
    }

    @Test
    void theEnvironmentVariableWinsOverDatasourceDefaults() {
        MockEnvironment environment = new MockEnvironment()
                .withProperty("spring.datasource.url", "jdbc:postgresql://localhost/default")
                .withProperty("DATABASE_URL", "postgres://u:p@prod:5432/loans");

        processor.postProcessEnvironment(environment, new SpringApplication());

        assertThat(environment.getProperty("spring.datasource.url")).isEqualTo("jdbc:postgresql://prod:5432/loans");
        assertThat(environment.getProperty("spring.datasource.username")).isEqualTo("u");
    }

    @Test
    void withoutTheVariableNothingChanges() {
        MockEnvironment environment = new MockEnvironment()
                .withProperty("spring.datasource.url", "jdbc:postgresql://localhost/default");

        processor.postProcessEnvironment(environment, new SpringApplication());

        assertThat(environment.getProperty("spring.datasource.url")).isEqualTo("jdbc:postgresql://localhost/default");
        assertThat(environment.getProperty("spring.datasource.username")).isNull();
    }
}
