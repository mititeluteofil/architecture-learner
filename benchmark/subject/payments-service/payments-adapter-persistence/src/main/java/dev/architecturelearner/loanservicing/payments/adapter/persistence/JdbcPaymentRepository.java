package dev.architecturelearner.loanservicing.payments.adapter.persistence;

import dev.architecturelearner.loanservicing.payments.application.port.out.PaymentRepository;
import dev.architecturelearner.loanservicing.payments.domain.model.Money;
import dev.architecturelearner.loanservicing.payments.domain.model.Payment;
import dev.architecturelearner.loanservicing.payments.domain.model.PaymentId;
import org.springframework.jdbc.core.simple.JdbcClient;
import org.springframework.stereotype.Repository;

import java.time.Clock;
import java.time.LocalDate;
import java.time.OffsetDateTime;
import java.time.ZoneOffset;
import java.util.Currency;
import java.util.Optional;
import java.util.UUID;

/** {@code payments} table. Payments are immutable once received, so there is only an insert. */
@Repository
public class JdbcPaymentRepository implements PaymentRepository {

    private final JdbcClient jdbc;
    private final Clock clock;

    public JdbcPaymentRepository(JdbcClient jdbc, Clock clock) {
        this.jdbc = jdbc;
        this.clock = clock;
    }

    @Override
    public void save(Payment payment) {
        Transactions.requireActive("Saving a payment");
        jdbc.sql("""
                        INSERT INTO payments (id, loan_id, amount, currency, received_on, created_at)
                        VALUES (:id, :loanId, :amount, :currency, :receivedOn, :createdAt)
                        """)
                .param("id", payment.id().value())
                .param("loanId", payment.loanId())
                .param("amount", payment.amount().amount())
                .param("currency", payment.amount().currency().getCurrencyCode())
                .param("receivedOn", payment.receivedOn())
                .param("createdAt", OffsetDateTime.ofInstant(clock.instant(), ZoneOffset.UTC))
                .update();
    }

    @Override
    public Optional<Payment> findById(UUID id) {
        return jdbc.sql("SELECT id, loan_id, amount, currency, received_on FROM payments WHERE id = :id")
                .param("id", id)
                .query((rs, n) -> new Payment(new PaymentId(rs.getObject("id", UUID.class)),
                        rs.getObject("loan_id", UUID.class),
                        new Money(rs.getBigDecimal("amount"), Currency.getInstance(rs.getString("currency").trim())),
                        rs.getObject("received_on", LocalDate.class)))
                .optional();
    }
}
