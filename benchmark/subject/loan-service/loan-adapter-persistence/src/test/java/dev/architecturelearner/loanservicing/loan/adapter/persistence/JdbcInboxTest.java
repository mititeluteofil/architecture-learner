package dev.architecturelearner.loanservicing.loan.adapter.persistence;

import org.junit.jupiter.api.BeforeEach;
import org.junit.jupiter.api.Test;

import java.time.Clock;
import java.time.Instant;
import java.util.UUID;

import static dev.architecturelearner.loanservicing.loan.adapter.persistence.PostgresTestSupport.JDBC;
import static dev.architecturelearner.loanservicing.loan.adapter.persistence.PostgresTestSupport.TX;
import static dev.architecturelearner.loanservicing.loan.adapter.persistence.PostgresTestSupport.count;
import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

class JdbcInboxTest {

    private final JdbcInbox inbox = new JdbcInbox(JDBC, Clock.systemUTC());
    private final JdbcOutboxStore outbox = new JdbcOutboxStore(JDBC, TX);

    @BeforeEach
    void clean() {
        PostgresTestSupport.emptyTables();
        JDBC.sql("TRUNCATE inbox").update();
    }

    @Test
    void theSecondDeliveryOfAMessageIdIsADuplicate() {
        UUID id = UUID.randomUUID();

        assertThat(inbox.firstDelivery(id)).isTrue();
        assertThat(inbox.firstDelivery(id)).isFalse();
        assertThat(inbox.firstDelivery(UUID.randomUUID())).isTrue();
        assertThat(count("inbox")).isEqualTo(2);
    }

    @Test
    void anInboxRowRolledBackWithTheWorkIsNotADuplicateOnRedelivery() {
        UUID id = UUID.randomUUID();

        assertThatThrownBy(() -> TX.executeWithoutResult(status -> {
            assertThat(inbox.firstDelivery(id)).isTrue();
            throw new IllegalStateException("the work failed");
        })).isInstanceOf(IllegalStateException.class);

        assertThat(inbox.firstDelivery(id)).isTrue();
    }

    @Test
    void appendedRowsAreRelayedLikeEvents() {
        UUID id = UUID.randomUUID();
        UUID loan = UUID.randomUUID();
        TX.executeWithoutResult(status -> outbox.append(id, "Loan", loan, "loan.PaymentAppliedToLoan.v1",
            "{\"loanId\":\"" + loan + "\"}", "{\"ce_type\":\"loan.PaymentAppliedToLoan.v1\"}", Instant.now()));

        var seen = new java.util.ArrayList<JdbcOutboxStore.OutboxRow>();
        int published = outbox.relayBatch(10, seen::add);

        assertThat(published).isEqualTo(1);
        assertThat(seen).singleElement().satisfies(row -> {
            assertThat(row.id()).isEqualTo(id);
            assertThat(row.aggregateId()).isEqualTo(loan);
            assertThat(row.eventType()).isEqualTo("loan.PaymentAppliedToLoan.v1");
            assertThat(row.payload()).contains(loan.toString());
        });
    }
}
