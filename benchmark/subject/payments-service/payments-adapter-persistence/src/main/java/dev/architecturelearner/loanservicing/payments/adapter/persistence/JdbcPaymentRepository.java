package dev.architecturelearner.loanservicing.payments.adapter.persistence;

import dev.architecturelearner.loanservicing.payments.application.port.out.PaymentRepository;
import dev.architecturelearner.loanservicing.payments.domain.error.DuplicateIdempotencyKey;
import dev.architecturelearner.loanservicing.payments.domain.model.LoanId;
import dev.architecturelearner.loanservicing.payments.domain.model.Money;
import dev.architecturelearner.loanservicing.payments.domain.model.Payment;
import dev.architecturelearner.loanservicing.payments.domain.model.PaymentId;
import org.springframework.dao.DuplicateKeyException;
import org.springframework.jdbc.core.simple.JdbcClient;

import java.sql.ResultSet;
import java.sql.SQLException;
import java.time.LocalDate;
import java.util.Currency;
import java.util.Optional;
import java.util.UUID;

public final class JdbcPaymentRepository implements PaymentRepository {

    private static final String COLUMNS =
        "id, loan_id, amount, currency, received_on, idempotency_key, request_hash, created_at";

    private final JdbcClient jdbc;

    public JdbcPaymentRepository(JdbcClient jdbc) {
        this.jdbc = jdbc;
    }

    @Override
    public void insert(Payment payment) {
        try {
            jdbc.sql("""
                    INSERT INTO payments (id, loan_id, amount, currency, received_on, idempotency_key, request_hash,
                                          created_at)
                    VALUES (:id, :loan, :amount, :currency, :receivedOn, :key, :hash, :createdAt)
                    """)
                .param("id", payment.id().value())
                .param("loan", payment.loanId().value())
                .param("amount", payment.amount().amount())
                .param("currency", payment.amount().currency().getCurrencyCode())
                .param("receivedOn", payment.receivedOn())
                .param("key", payment.idempotencyKey())
                .param("hash", payment.requestHash())
                .param("createdAt", Rows.timestamp(payment.createdAt()))
                .update();
        } catch (DuplicateKeyException e) {
            throw new DuplicateIdempotencyKey(payment.idempotencyKey());
        }
    }

    @Override
    public Optional<Payment> findById(PaymentId id) {
        return jdbc.sql("SELECT " + COLUMNS + " FROM payments WHERE id = :id").param("id", id.value())
            .query(JdbcPaymentRepository::map).optional();
    }

    @Override
    public Optional<Payment> findByIdempotencyKey(String key) {
        return jdbc.sql("SELECT " + COLUMNS + " FROM payments WHERE idempotency_key = :key").param("key", key)
            .query(JdbcPaymentRepository::map).optional();
    }

    private static Payment map(ResultSet rs, int row) throws SQLException {
        return new Payment(new PaymentId(rs.getObject("id", UUID.class)),
            new LoanId(rs.getObject("loan_id", UUID.class)),
            new Money(rs.getBigDecimal("amount"), Currency.getInstance(rs.getString("currency"))),
            rs.getObject("received_on", LocalDate.class), rs.getString("idempotency_key"),
            rs.getString("request_hash"), Rows.instant(rs, "created_at"));
    }
}
