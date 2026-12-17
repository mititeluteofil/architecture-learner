package dev.architecturelearner.loanservicing.payments.adapter.persistence;

import org.springframework.jdbc.core.simple.JdbcClient;
import org.springframework.stereotype.Component;

import java.time.Clock;
import java.time.OffsetDateTime;
import java.time.ZoneOffset;
import java.util.UUID;

/**
 * {@code inbox} table (ADR-0024). The insert must be in the same transaction as the work it guards, so it refuses
 * to run without one: a committed inbox row with rolled-back work would lose the message.
 */
@Component
public class JdbcInbox implements dev.architecturelearner.loanservicing.payments.application.port.out.Inbox {

    private final JdbcClient jdbc;
    private final Clock clock;

    public JdbcInbox(JdbcClient jdbc, Clock clock) {
        this.jdbc = jdbc;
        this.clock = clock;
    }

    /** Records the message; {@code false} means it was seen before and must be skipped. */
    @Override
    public boolean firstDelivery(UUID messageId) {
        Transactions.requireActive("Writing to the inbox");
        int inserted = jdbc.sql("""
                        INSERT INTO inbox (message_id, received_at) VALUES (:id, :receivedAt)
                        ON CONFLICT (message_id) DO NOTHING
                        """)
                .param("id", messageId)
                .param("receivedAt", OffsetDateTime.ofInstant(clock.instant(), ZoneOffset.UTC))
                .update();
        return inserted == 1;
    }
}
