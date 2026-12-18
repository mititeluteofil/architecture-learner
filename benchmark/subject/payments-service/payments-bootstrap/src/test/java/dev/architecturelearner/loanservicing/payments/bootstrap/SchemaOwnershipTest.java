package dev.architecturelearner.loanservicing.payments.bootstrap;

import org.junit.jupiter.api.BeforeAll;
import org.junit.jupiter.api.Test;
import org.springframework.boot.WebApplicationType;
import org.springframework.boot.builder.SpringApplicationBuilder;
import org.springframework.context.ConfigurableApplicationContext;

import java.sql.Connection;
import java.sql.ResultSet;
import java.sql.SQLException;
import java.sql.Statement;

import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

/** ADR-0022: separate schema and DB user on one server. Payments never reads loan tables, and the database enforces it. */
class SchemaOwnershipTest {

    @BeforeAll
    static void loanTablesExist() {
        TestInfrastructure.migrateLoanSchema();
    }

    @Test
    void paymentsUserCannotReadTheLoanTables() throws Exception {
        try (Connection connection = TestInfrastructure.paymentsConnection(); Statement statement = connection.createStatement()) {
            for (String table : new String[]{"public.loans", "public.installments", "public.outbox", "public.inbox"}) {
                assertThatThrownBy(() -> statement.executeQuery("SELECT count(*) FROM " + table))
                        .as(table).isInstanceOf(SQLException.class).hasMessageContaining("permission denied");
            }
        }
    }

    @Test
    void theOwnerCanReadTheLoanTablesSoTheyReallyExist() throws Exception {
        try (Connection connection = TestInfrastructure.ownerConnection(); Statement statement = connection.createStatement();
             ResultSet rs = statement.executeQuery("SELECT count(*) FROM public.loans")) {
            assertThat(rs.next()).isTrue();
        }
    }

    @Test
    void paymentsRunsMigrationsAndItsQueriesInItsOwnSchemaAsItsOwnUser() throws Exception {
        try (ConfigurableApplicationContext context = new SpringApplicationBuilder(PaymentsServiceApplication.class)
                .web(WebApplicationType.SERVLET)
                .properties("spring.config.name=" + PaymentsServiceApplication.CONFIG_NAME)
                .run("--server.port=0")) {
            assertThat(context.getEnvironment().getProperty("spring.datasource.username"))
                    .isEqualTo(TestInfrastructure.PAYMENTS_USER);
        }
        try (Connection connection = TestInfrastructure.paymentsConnection(); Statement statement = connection.createStatement()) {
            for (String table : new String[]{"payments", "payment_sagas", "refunds", "outbox", "inbox",
                    "idempotency_keys", "loan_view"}) {
                try (ResultSet rs = statement.executeQuery("SELECT count(*) FROM payments." + table)) {
                    assertThat(rs.next()).as(table).isTrue();
                }
            }
        }
    }
}
