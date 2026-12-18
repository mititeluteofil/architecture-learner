package dev.architecturelearner.loanservicing.payments.adapter.persistence;

import dev.architecturelearner.loanservicing.payments.application.port.out.SagaRepository;
import dev.architecturelearner.loanservicing.payments.domain.error.SagaConcurrentModification;
import dev.architecturelearner.loanservicing.payments.domain.model.CommandId;
import dev.architecturelearner.loanservicing.payments.domain.model.LoanId;
import dev.architecturelearner.loanservicing.payments.domain.model.Money;
import dev.architecturelearner.loanservicing.payments.domain.model.PaymentId;
import dev.architecturelearner.loanservicing.payments.domain.model.RejectionReason;
import dev.architecturelearner.loanservicing.payments.domain.model.SagaId;
import dev.architecturelearner.loanservicing.payments.domain.saga.PaymentAllocationSaga;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaState;
import org.springframework.jdbc.core.simple.JdbcClient;

import java.sql.ResultSet;
import java.sql.SQLException;
import java.time.Clock;
import java.time.Instant;
import java.util.Currency;
import java.util.List;
import java.util.Optional;
import java.util.UUID;

/** {@code payment_sagas}, with an optimistic version check on every update (the saga's {@code version}). */
public final class JdbcSagaRepository implements SagaRepository {

    private static final String SELECT = """
        SELECT s.id, s.payment_id, s.command_id, s.state, s.step, s.attempts, s.deadline, s.version,
               s.applied_amount, s.excess_amount, s.rejection_reason, s.failure_reason,
               p.loan_id, p.amount, p.currency
          FROM payment_sagas s JOIN payments p ON p.id = s.payment_id
        """;

    private final JdbcClient jdbc;
    private final Clock clock;

    public JdbcSagaRepository(JdbcClient jdbc, Clock clock) {
        this.jdbc = jdbc;
        this.clock = clock;
    }

    @Override
    public void insert(PaymentAllocationSaga saga) {
        jdbc.sql("""
                INSERT INTO payment_sagas (id, payment_id, command_id, state, step, attempts, deadline, version,
                                           applied_amount, excess_amount, rejection_reason, failure_reason,
                                           created_at, updated_at)
                VALUES (:id, :payment, :command, :state, :step, :attempts, :deadline, :version,
                        :applied, :excess, :rejection, :failure, :now, :now)
                """)
            .param("id", saga.id().value())
            .param("payment", saga.paymentId().value())
            .param("command", saga.commandId().value())
            .param("state", saga.state().code())
            .param("step", saga.state().step())
            .param("attempts", saga.attempts())
            .param("deadline", Rows.timestamp(saga.deadline()))
            .param("version", saga.version())
            .param("applied", saga.applied() == null ? null : saga.applied().amount())
            .param("excess", saga.excess() == null ? null : saga.excess().amount())
            .param("rejection", saga.rejection() == null ? null : saga.rejection().name())
            .param("failure", saga.failure())
            .param("now", Rows.timestamp(clock.instant()))
            .update();
    }

    @Override
    public void update(PaymentAllocationSaga saga) {
        int updated = jdbc.sql("""
                UPDATE payment_sagas
                   SET state = :state, step = :step, attempts = :attempts, deadline = :deadline,
                       applied_amount = :applied, excess_amount = :excess, rejection_reason = :rejection,
                       failure_reason = :failure, version = version + 1, updated_at = :now
                 WHERE id = :id AND version = :version
                """)
            .param("id", saga.id().value())
            .param("state", saga.state().code())
            .param("step", saga.state().step())
            .param("attempts", saga.attempts())
            .param("deadline", Rows.timestamp(saga.deadline()))
            .param("applied", saga.applied() == null ? null : saga.applied().amount())
            .param("excess", saga.excess() == null ? null : saga.excess().amount())
            .param("rejection", saga.rejection() == null ? null : saga.rejection().name())
            .param("failure", saga.failure())
            .param("version", saga.version())
            .param("now", Rows.timestamp(clock.instant()))
            .update();
        if (updated == 0) {
            throw new SagaConcurrentModification(saga.id().toString(), saga.version());
        }
    }

    @Override
    public Optional<PaymentAllocationSaga> findById(SagaId id) {
        return jdbc.sql(SELECT + " WHERE s.id = :id").param("id", id.value())
            .query(JdbcSagaRepository::map).optional();
    }

    @Override
    public Optional<PaymentAllocationSaga> findByPaymentId(PaymentId paymentId) {
        return jdbc.sql(SELECT + " WHERE s.payment_id = :payment").param("payment", paymentId.value())
            .query(JdbcSagaRepository::map).optional();
    }

    @Override
    public List<SagaId> findDue(Instant now, int limit) {
        return jdbc.sql("""
                SELECT id FROM payment_sagas
                 WHERE state = 'AWAITING_LOAN' AND deadline <= :now
                 ORDER BY deadline
                 LIMIT :limit
                """)
            .param("now", Rows.timestamp(now))
            .param("limit", limit)
            .query((rs, n) -> new SagaId(rs.getObject("id", UUID.class)))
            .list();
    }

    private static PaymentAllocationSaga map(ResultSet rs, int row) throws SQLException {
        Currency currency = Currency.getInstance(rs.getString("currency"));
        String rejection = rs.getString("rejection_reason");
        return new PaymentAllocationSaga(new SagaId(rs.getObject("id", UUID.class)),
            new PaymentId(rs.getObject("payment_id", UUID.class)), new LoanId(rs.getObject("loan_id", UUID.class)),
            new Money(rs.getBigDecimal("amount"), currency), new CommandId(rs.getObject("command_id", UUID.class)),
            SagaState.of(rs.getString("state"), rs.getString("step")), rs.getInt("attempts"),
            Rows.instant(rs, "deadline"), rs.getLong("version"), Rows.money(rs, "applied_amount", currency),
            Rows.money(rs, "excess_amount", currency), rejection == null ? null : RejectionReason.valueOf(rejection),
            rs.getString("failure_reason"));
    }
}
