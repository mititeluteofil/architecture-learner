package dev.architecturelearner.loanservicing.loan.bootstrap;

import org.junit.jupiter.api.Test;
import org.springframework.mock.env.MockEnvironment;

import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

class DatabaseUrlEnvironmentPostProcessorTest {

    private final DatabaseUrlEnvironmentPostProcessor processor = new DatabaseUrlEnvironmentPostProcessor();

    private MockEnvironment process(String databaseUrl) {
        MockEnvironment env = new MockEnvironment()
                .withProperty("spring.datasource.url", "jdbc:postgresql://default:5432/default");
        if (databaseUrl != null) {
            env.setProperty("DATABASE_URL", databaseUrl);
        }
        processor.postProcessEnvironment(env, null);
        return env;
    }

    @Test
    void translatesTheContractUrlIntoDatasourceProperties() {
        MockEnvironment env = process("postgres://loan:s3cret@db.internal:6543/loans");
        assertThat(env.getProperty("spring.datasource.url")).isEqualTo("jdbc:postgresql://db.internal:6543/loans");
        assertThat(env.getProperty("spring.datasource.username")).isEqualTo("loan");
        assertThat(env.getProperty("spring.datasource.password")).isEqualTo("s3cret");
    }

    @Test
    void decodesPercentEncodedCredentialsAndKeepsAPlus() {
        MockEnvironment env = process("postgresql://us%40er:p%40ss%3Aw%2Frd+1%25@host/loans?sslmode=require");
        assertThat(env.getProperty("spring.datasource.url"))
                .isEqualTo("jdbc:postgresql://host:5432/loans?sslmode=require");
        assertThat(env.getProperty("spring.datasource.username")).isEqualTo("us@er");
        assertThat(env.getProperty("spring.datasource.password")).isEqualTo("p@ss:w/rd+1%");
    }

    @Test
    void aMissingVariableLeavesTheDefaultsAlone() {
        MockEnvironment env = process(null);
        assertThat(env.getProperty("spring.datasource.url")).isEqualTo("jdbc:postgresql://default:5432/default");
        assertThat(env.getProperty("spring.datasource.username")).isNull();
    }

    @Test
    void aBlankVariableIsTreatedAsMissing() {
        assertThat(process("  ").getProperty("spring.datasource.url"))
                .isEqualTo("jdbc:postgresql://default:5432/default");
    }

    @Test
    void aUrlWithoutUserInfoSetsOnlyTheUrl() {
        MockEnvironment env = process("postgres://host:5432/loans");
        assertThat(env.getProperty("spring.datasource.url")).isEqualTo("jdbc:postgresql://host:5432/loans");
        assertThat(env.getProperty("spring.datasource.username")).isNull();
    }

    @Test
    void anUnsupportedUrlIsRefusedWithoutEchoingThePassword() {
        assertThatThrownBy(() -> process("mysql://user:topsecret@host/db"))
                .isInstanceOf(IllegalArgumentException.class)
                .hasMessageContaining("DATABASE_URL").hasMessageNotContaining("topsecret");
        assertThatThrownBy(() -> process("postgres://user:topsecret@host"))
                .isInstanceOf(IllegalArgumentException.class).hasMessageNotContaining("topsecret");
    }
}
