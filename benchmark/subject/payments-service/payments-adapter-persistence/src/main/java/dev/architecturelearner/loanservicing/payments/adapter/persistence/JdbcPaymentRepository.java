package dev.architecturelearner.loanservicing.payments.adapter.persistence;

import dev.architecturelearner.loanservicing.payments.application.port.out.PaymentRepository;
import dev.architecturelearner.loanservicing.payments.domain.model.LoanId;
import dev.architecturelearner.loanservicing.payments.domain.model.Money;
import dev.architecturelearner.loanservicing.payments.domain.model.Payment;
import dev.architecturelearner.loanservicing.payments.domain.model.PaymentId;
import dev.architecturelearner.loanservicing.payments.domain.model.RejectionReason;
import org.springframework.jdbc.core.simple.JdbcClient;

import java.time.Clock;
import java.util.Optional;
import java.util.UUID;

public final class JdbcPaymentRepository implements PaymentRepository {

    private final JdbcClient jdbc;
    private final Clock clock;

    public JdbcPaymentRepository(JdbcClient jdbc, Clock clock) {
        this.jdbc = jdbc;
        this.clock = clock;
    }

    @Override
    public Optional<Payment> findById(PaymentId id) {
        return jdbc.sql("""
                SELECT id, loan_id, amount, currency, received_on, applied_amount, excess_amount, rejection_reason
                FROM payments WHERE id = :id
                """)
                .param("id", id.value())
                .query((rs, row) -> {
                    String currency = rs.getString("currency");
                    String rejection = rs.getString("rejection_reason");
                    return new Payment(new PaymentId(rs.getObject("id", UUID.class)),
                            new LoanId(rs.getObject("loan_id", UUID.class)), Rows.money(rs, "amount", currency),
                            rs.getObject("received_on", java.time.LocalDate.class),
                            Rows.money(rs, "applied_amount", currency), Rows.money(rs, "excess_amount", currency),
                            rejection == null ? null : RejectionReason.valueOf(rejection));
                }).optional();
    }

    @Override
    public void save(Payment payment) {
        Money applied = payment.applied();
        Money excess = payment.excess();
        jdbc.sql("""
                INSERT INTO payments (id, loan_id, amount, currency, received_on, applied_amount, excess_amount,
                                      rejection_reason, created_at, updated_at)
                VALUES (:id, :loan, :amount, :currency, :receivedOn, :applied, :excess, :rejection, :now, :now)
                ON CONFLICT (id) DO UPDATE SET applied_amount = EXCLUDED.applied_amount,
                    excess_amount = EXCLUDED.excess_amount, rejection_reason = EXCLUDED.rejection_reason,
                    updated_at = EXCLUDED.updated_at
                """)
                .param("id", payment.id().value())
                .param("loan", payment.loanId().value())
                .param("amount", payment.amount().amount())
                .param("currency", payment.amount().currency().getCurrencyCode())
                .param("receivedOn", payment.receivedOn())
                .param("applied", applied == null ? null : applied.amount(), java.sql.Types.NUMERIC)
                .param("excess", excess == null ? null : excess.amount(), java.sql.Types.NUMERIC)
                .param("rejection", payment.rejection() == null ? null : payment.rejection().name(),
                        java.sql.Types.VARCHAR)
                .param("now", Rows.timestamp(clock.instant()))
                .update();
    }
}
