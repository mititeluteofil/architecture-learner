package dev.architecturelearner.loanservicing.payments.adapter.persistence;

import dev.architecturelearner.loanservicing.payments.application.port.out.RefundRepository;
import dev.architecturelearner.loanservicing.payments.domain.model.Money;
import dev.architecturelearner.loanservicing.payments.domain.model.PaymentId;
import dev.architecturelearner.loanservicing.payments.domain.model.Refund;
import dev.architecturelearner.loanservicing.payments.domain.model.RefundCause;
import dev.architecturelearner.loanservicing.payments.domain.model.RefundId;
import dev.architecturelearner.loanservicing.payments.domain.model.RefundStatus;
import dev.architecturelearner.loanservicing.payments.domain.model.SagaId;
import org.springframework.jdbc.core.simple.JdbcClient;

import java.sql.ResultSet;
import java.sql.SQLException;
import java.time.Instant;
import java.util.Currency;
import java.util.List;
import java.util.UUID;

public final class JdbcRefundRepository implements RefundRepository {

    private static final String COLUMNS =
        "id, payment_id, saga_id, amount, currency, cause, status, attempts, last_error, created_at, issued_at";

    private final JdbcClient jdbc;

    public JdbcRefundRepository(JdbcClient jdbc) {
        this.jdbc = jdbc;
    }

    @Override
    public void insertIfAbsent(Refund refund) {
        jdbc.sql("""
                INSERT INTO refunds (id, payment_id, saga_id, amount, currency, cause, status, attempts, created_at)
                VALUES (:id, :payment, :saga, :amount, :currency, :cause, :status, 0, :createdAt)
                ON CONFLICT (id) DO NOTHING
                """)
            .param("id", refund.id().value())
            .param("payment", refund.paymentId().value())
            .param("saga", refund.sagaId().value())
            .param("amount", refund.amount().amount())
            .param("currency", refund.amount().currency().getCurrencyCode())
            .param("cause", refund.cause().name())
            .param("status", refund.status().name())
            .param("createdAt", Rows.timestamp(refund.createdAt()))
            .update();
    }

    @Override
    public List<Refund> findPending(int limit) {
        return jdbc.sql("SELECT " + COLUMNS + " FROM refunds WHERE status = 'PENDING' ORDER BY created_at LIMIT :limit")
            .param("limit", limit).query(JdbcRefundRepository::map).list();
    }

    @Override
    public List<Refund> findForPayment(PaymentId paymentId) {
        return jdbc.sql("SELECT " + COLUMNS + " FROM refunds WHERE payment_id = :payment ORDER BY created_at")
            .param("payment", paymentId.value()).query(JdbcRefundRepository::map).list();
    }

    @Override
    public boolean markIssued(RefundId id, Instant at) {
        return jdbc.sql("""
                UPDATE refunds SET status = 'ISSUED', issued_at = :at, attempts = attempts + 1, last_error = NULL
                 WHERE id = :id AND status = 'PENDING'
                """)
            .param("id", id.value()).param("at", Rows.timestamp(at)).update() == 1;
    }

    @Override
    public void recordFailure(RefundId id, String error) {
        jdbc.sql("UPDATE refunds SET attempts = attempts + 1, last_error = :error WHERE id = :id")
            .param("id", id.value()).param("error", error).update();
    }

    private static Refund map(ResultSet rs, int row) throws SQLException {
        return new Refund(new RefundId(rs.getObject("id", UUID.class)),
            new PaymentId(rs.getObject("payment_id", UUID.class)), new SagaId(rs.getObject("saga_id", UUID.class)),
            new Money(rs.getBigDecimal("amount"), Currency.getInstance(rs.getString("currency"))),
            RefundCause.valueOf(rs.getString("cause")), RefundStatus.valueOf(rs.getString("status")),
            rs.getInt("attempts"), rs.getString("last_error"), Rows.instant(rs, "created_at"),
            Rows.instant(rs, "issued_at"));
    }
}
