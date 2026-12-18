package dev.architecturelearner.loanservicing.payments.adapter.persistence;

import dev.architecturelearner.loanservicing.payments.application.port.out.RefundRepository;
import dev.architecturelearner.loanservicing.payments.domain.model.PaymentId;
import dev.architecturelearner.loanservicing.payments.domain.model.Refund;
import dev.architecturelearner.loanservicing.payments.domain.model.RefundId;
import dev.architecturelearner.loanservicing.payments.domain.model.RefundReason;
import org.springframework.jdbc.core.simple.JdbcClient;

import java.time.Clock;
import java.util.Optional;
import java.util.UUID;

public final class JdbcRefundRepository implements RefundRepository {

    private final JdbcClient jdbc;
    private final Clock clock;

    public JdbcRefundRepository(JdbcClient jdbc, Clock clock) {
        this.jdbc = jdbc;
        this.clock = clock;
    }

    @Override
    public Optional<Refund> findByPayment(PaymentId paymentId) {
        return jdbc.sql("""
                SELECT id, payment_id, amount, currency, reason, status, attempts FROM refunds WHERE payment_id = :payment
                """)
                .param("payment", paymentId.value())
                .query((rs, row) -> new Refund(new RefundId(rs.getObject("id", UUID.class)),
                        new PaymentId(rs.getObject("payment_id", UUID.class)),
                        Rows.money(rs, "amount", rs.getString("currency")),
                        RefundReason.valueOf(rs.getString("reason")), Refund.Status.valueOf(rs.getString("status")),
                        rs.getInt("attempts")))
                .optional();
    }

    @Override
    public void save(Refund refund) {
        jdbc.sql("""
                INSERT INTO refunds (id, payment_id, amount, currency, reason, status, attempts, created_at, updated_at)
                VALUES (:id, :payment, :amount, :currency, :reason, :status, :attempts, :now, :now)
                ON CONFLICT (id) DO UPDATE SET status = EXCLUDED.status, attempts = EXCLUDED.attempts,
                    updated_at = EXCLUDED.updated_at
                """)
                .param("id", refund.id().value())
                .param("payment", refund.paymentId().value())
                .param("amount", refund.amount().amount())
                .param("currency", refund.amount().currency().getCurrencyCode())
                .param("reason", refund.reason().name())
                .param("status", refund.status().name())
                .param("attempts", refund.attempts())
                .param("now", Rows.timestamp(clock.instant()))
                .update();
    }
}
