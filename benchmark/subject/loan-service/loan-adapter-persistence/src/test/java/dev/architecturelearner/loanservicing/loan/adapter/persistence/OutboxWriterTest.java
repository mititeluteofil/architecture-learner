package dev.architecturelearner.loanservicing.loan.adapter.persistence;

import dev.architecturelearner.loanservicing.loan.domain.event.LoanActivated;
import dev.architecturelearner.loanservicing.loan.domain.event.LoanEvent;
import dev.architecturelearner.loanservicing.loan.domain.model.Loan;
import org.junit.jupiter.api.BeforeEach;
import org.junit.jupiter.api.Test;

import java.time.Clock;
import java.time.Instant;
import java.time.LocalDate;
import java.time.ZoneOffset;
import java.util.ArrayList;
import java.util.List;

import static dev.architecturelearner.loanservicing.loan.adapter.persistence.PostgresTestSupport.JDBC;
import static dev.architecturelearner.loanservicing.loan.adapter.persistence.PostgresTestSupport.draftLoan;
import static org.assertj.core.api.Assertions.assertThat;

class OutboxWriterTest {

    @BeforeEach
    void clean() {
        PostgresTestSupport.emptyTables();
    }

    @Test
    void eventsFromOneCommandKeepTheirOrderEvenWithTheSameClockReading() {
        Loan loan = draftLoan();
        List<LoanEvent> events = new ArrayList<>(loan.pullEvents());
        loan.activate(LocalDate.of(2029, 12, 1));
        events.addAll(loan.pullEvents());
        Clock frozen = Clock.fixed(Instant.parse("2030-01-01T10:00:00.123456789Z"), ZoneOffset.UTC);

        new OutboxWriter(JDBC, frozen, PersistenceFixtures.serializer()).publish(events);

        List<String> types = JDBC.sql("SELECT event_type FROM outbox ORDER BY occurred_at")
            .query(String.class).list();
        assertThat(types).containsExactly("loan.LoanOriginated.v1", "loan.LoanActivated.v1");
        assertThat(events.get(1)).isInstanceOf(LoanActivated.class);
        var rows = JDBC.sql("SELECT aggregate_type, aggregate_id, published_at, attempts FROM outbox").query().listOfRows();
        assertThat(rows).hasSize(2).allSatisfy(row -> {
            assertThat(row.get("aggregate_type")).isEqualTo("Loan");
            assertThat(row.get("aggregate_id")).isEqualTo(loan.id().value());
            assertThat(row.get("published_at")).isNull();
            assertThat(row.get("attempts")).isEqualTo(0);
        });
    }
}
