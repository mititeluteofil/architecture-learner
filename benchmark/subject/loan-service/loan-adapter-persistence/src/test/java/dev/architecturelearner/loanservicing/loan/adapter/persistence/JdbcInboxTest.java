package dev.architecturelearner.loanservicing.loan.adapter.persistence;

import org.junit.jupiter.api.BeforeEach;
import org.junit.jupiter.api.Test;

import java.time.Clock;
import java.util.UUID;

import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

/** ADR-0024: the inbox turns a second delivery into a no-op, and only inside the work's own transaction. */
class JdbcInboxTest {

    private final PostgresFixture db = new PostgresFixture();
    private final JdbcInbox inbox = new JdbcInbox(db.jdbc, Clock.systemUTC());

    @BeforeEach
    void clean() {
        db.clean();
    }

    @Test
    void theFirstDeliveryIsRecordedAndASecondOneIsRefused() {
        UUID id = UUID.randomUUID();

        assertThat(db.inTx(() -> inbox.firstDelivery(id))).isTrue();
        assertThat(db.inTx(() -> inbox.firstDelivery(id))).isFalse();
        assertThat(db.count("inbox")).isEqualTo(1);
    }

    @Test
    void differentMessagesAreIndependent() {
        assertThat(db.inTx(() -> inbox.firstDelivery(UUID.randomUUID()))).isTrue();
        assertThat(db.inTx(() -> inbox.firstDelivery(UUID.randomUUID()))).isTrue();
        assertThat(db.count("inbox")).isEqualTo(2);
    }

    @Test
    void aRolledBackTransactionLeavesNoInboxRowSoTheRedeliveryIsProcessed() {
        UUID id = UUID.randomUUID();

        assertThatThrownBy(() -> db.tx.executeWithoutResult(status -> {
            inbox.firstDelivery(id);
            throw new IllegalStateException("the work failed");
        })).isInstanceOf(IllegalStateException.class);

        assertThat(db.count("inbox")).isZero();
        assertThat(db.inTx(() -> inbox.firstDelivery(id))).isTrue();
    }

    @Test
    void itRefusesToRunWithoutATransaction() {
        assertThatThrownBy(() -> inbox.firstDelivery(UUID.randomUUID())).isInstanceOf(IllegalStateException.class);
    }
}
