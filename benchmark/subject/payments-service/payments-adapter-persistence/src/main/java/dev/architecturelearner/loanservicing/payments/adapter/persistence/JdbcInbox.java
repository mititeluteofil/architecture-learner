package dev.architecturelearner.loanservicing.payments.adapter.persistence;

import org.springframework.jdbc.core.simple.JdbcClient;

import java.time.Clock;
import java.util.UUID;

/**
 * Dedupe table for Kafka consumers (ADR-0024). The caller inserts in the same transaction as its work, so a
 * rolled-back message leaves no trace and is processed again on redelivery.
 */
public final class JdbcInbox {

    private final JdbcClient jdbc;
    private final Clock clock;

    public JdbcInbox(JdbcClient jdbc, Clock clock) {
        this.jdbc = jdbc;
        this.clock = clock;
    }

    /** True the first time a message id is seen; false for a duplicate. */
    public boolean firstDelivery(UUID messageId) {
        return jdbc.sql("""
                INSERT INTO inbox (message_id, received_at) VALUES (:id, :now)
                ON CONFLICT (message_id) DO NOTHING
                """)
            .param("id", messageId)
            .param("now", Rows.timestamp(clock.instant()))
            .update() == 1;
    }
}
