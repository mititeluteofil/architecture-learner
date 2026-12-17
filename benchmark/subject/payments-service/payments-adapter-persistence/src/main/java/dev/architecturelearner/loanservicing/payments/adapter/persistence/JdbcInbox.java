package dev.architecturelearner.loanservicing.payments.adapter.persistence;

import dev.architecturelearner.loanservicing.payments.application.port.out.Inbox;
import org.springframework.jdbc.core.simple.JdbcClient;

import java.sql.Timestamp;
import java.time.Clock;
import java.util.UUID;

/**
 * The {@code inbox} table (ADR-0024). The insert runs in the caller's transaction. Two deliveries racing on one id
 * serialise on the primary key: the second waits for the first to commit, then inserts nothing.
 */
public final class JdbcInbox implements Inbox {

    private final JdbcClient jdbc;
    private final Clock clock;

    public JdbcInbox(JdbcClient jdbc, Clock clock) {
        this.jdbc = jdbc;
        this.clock = clock;
    }

    @Override
    public boolean firstTime(UUID messageId) {
        return jdbc.sql("INSERT INTO inbox (message_id, received_at) VALUES (:id, :now) ON CONFLICT (message_id) DO NOTHING")
                .param("id", messageId).param("now", Timestamp.from(clock.instant()))
                .update() == 1;
    }
}
