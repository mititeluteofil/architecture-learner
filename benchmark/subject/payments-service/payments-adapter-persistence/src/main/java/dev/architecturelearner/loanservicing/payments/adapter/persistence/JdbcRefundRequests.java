package dev.architecturelearner.loanservicing.payments.adapter.persistence;

import dev.architecturelearner.loanservicing.payments.application.port.out.RefundRequests;
import dev.architecturelearner.loanservicing.payments.domain.model.Money;
import org.springframework.jdbc.core.simple.JdbcClient;
import org.springframework.stereotype.Repository;

import java.time.Clock;
import java.time.OffsetDateTime;
import java.time.ZoneOffset;
import java.util.Currency;
import java.util.List;
import java.util.UUID;

/** {@code refunds} table: the saga's refund requests, and the queue the refund worker drains. */
@Repository
public class JdbcRefundRequests implements RefundRequests {

    private final JdbcClient jdbc;
    private final Clock clock;

    public JdbcRefundRequests(JdbcClient jdbc, Clock clock) {
        this.jdbc = jdbc;
        this.clock = clock;
    }

    @Override
    public void request(UUID refundId, UUID paymentId, UUID sagaId, Money amount) {
        Transactions.requireActive("Requesting a refund");
        jdbc.sql("""
                        INSERT INTO refunds (id, payment_id, saga_id, amount, currency, status, attempts, requested_at)
                        VALUES (:id, :paymentId, :sagaId, :amount, :currency, 'REQUESTED', 0, :now)
                        ON CONFLICT (id) DO NOTHING
                        """)
                .param("id", refundId).param("paymentId", paymentId).param("sagaId", sagaId)
                .param("amount", amount.amount()).param("currency", amount.currency().getCurrencyCode())
                .param("now", OffsetDateTime.ofInstant(clock.instant(), ZoneOffset.UTC))
                .update();
    }

    @Override
    public List<Refund> lockRequested(int limit) {
        Transactions.requireActive("Locking refunds");
        return jdbc.sql("""
                        SELECT id, payment_id, saga_id, amount, currency, attempts
                          FROM refunds WHERE status = 'REQUESTED'
                         ORDER BY requested_at, id
                         LIMIT :limit
                           FOR UPDATE SKIP LOCKED
                        """)
                .param("limit", limit)
                .query((rs, n) -> new Refund(rs.getObject("id", UUID.class), rs.getObject("payment_id", UUID.class),
                        rs.getObject("saga_id", UUID.class),
                        new Money(rs.getBigDecimal("amount"), Currency.getInstance(rs.getString("currency").trim())),
                        rs.getInt("attempts")))
                .list();
    }

    @Override
    public void markIssued(UUID refundId) {
        jdbc.sql("UPDATE refunds SET status = 'ISSUED', issued_at = :now WHERE id = :id")
                .param("id", refundId)
                .param("now", OffsetDateTime.ofInstant(clock.instant(), ZoneOffset.UTC)).update();
    }

    @Override
    public void recordFailure(UUID refundId) {
        jdbc.sql("UPDATE refunds SET attempts = attempts + 1 WHERE id = :id").param("id", refundId).update();
    }
}
