package dev.architecturelearner.loanservicing.payments.adapter.persistence;

import dev.architecturelearner.loanservicing.payments.application.error.ConcurrentModification;
import dev.architecturelearner.loanservicing.payments.application.port.out.SagaRepository;
import dev.architecturelearner.loanservicing.payments.domain.model.PaymentId;
import dev.architecturelearner.loanservicing.payments.domain.model.Saga;
import dev.architecturelearner.loanservicing.payments.domain.model.SagaId;
import dev.architecturelearner.loanservicing.payments.domain.saga.PaymentAllocationSaga;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaState;
import org.springframework.jdbc.core.simple.JdbcClient;

import java.time.Instant;
import java.util.List;
import java.util.Optional;
import java.util.UUID;

/** {@code payment_sagas}: exactly the columns of ADR-0023, with {@code version} as the optimistic lock (ADR-0019). */
public final class JdbcSagaRepository implements SagaRepository {

    private static final String COLUMNS = "id, payment_id, state, step, attempts, deadline, version";

    private final JdbcClient jdbc;

    public JdbcSagaRepository(JdbcClient jdbc) {
        this.jdbc = jdbc;
    }

    @Override
    public void insert(Saga saga) {
        SagaState state = stored(saga);
        jdbc.sql("""
                INSERT INTO payment_sagas (id, payment_id, state, step, attempts, deadline, version)
                VALUES (:id, :payment, :state, :step, :attempts, :deadline, :version)
                """)
                .param("id", saga.id().value())
                .param("payment", saga.paymentId().value())
                .param("state", PaymentAllocationSaga.nameOf(state))
                .param("step", PaymentAllocationSaga.stepOf(state).name())
                .param("attempts", PaymentAllocationSaga.attemptsOf(state))
                .param("deadline", Rows.timestamp(saga.deadline()), java.sql.Types.TIMESTAMP)
                .param("version", saga.version())
                .update();
    }

    @Override
    public Optional<Saga> findByPaymentId(PaymentId paymentId) {
        return jdbc.sql("SELECT " + COLUMNS + " FROM payment_sagas WHERE payment_id = :payment")
                .param("payment", paymentId.value())
                .query((rs, row) -> map(rs)).optional();
    }

    @Override
    public Optional<Saga> lockById(SagaId id) {
        return jdbc.sql("SELECT " + COLUMNS + " FROM payment_sagas WHERE id = :id FOR UPDATE")
                .param("id", id.value())
                .query((rs, row) -> map(rs)).optional();
    }

    @Override
    public void update(Saga saga) {
        SagaState state = stored(saga);
        int updated = jdbc.sql("""
                UPDATE payment_sagas SET state = :state, step = :step, attempts = :attempts, deadline = :deadline,
                    version = version + 1
                WHERE id = :id AND version = :version
                """)
                .param("id", saga.id().value())
                .param("state", PaymentAllocationSaga.nameOf(state))
                .param("step", PaymentAllocationSaga.stepOf(state).name())
                .param("attempts", PaymentAllocationSaga.attemptsOf(state))
                .param("deadline", Rows.timestamp(saga.deadline()), java.sql.Types.TIMESTAMP)
                .param("version", saga.version())
                .update();
        if (updated == 0) {
            throw new ConcurrentModification(saga.id());
        }
    }

    @Override
    public List<SagaId> findDueAwaitingLoan(Instant now, int limit) {
        return due("AWAITING_LOAN", now, limit);
    }

    @Override
    public List<SagaId> findDueRefunds(Instant now, int limit) {
        return due("REFUND_PENDING", now, limit);
    }

    private List<SagaId> due(String state, Instant now, int limit) {
        return jdbc.sql("""
                SELECT id FROM payment_sagas WHERE state = :state AND deadline <= :now
                ORDER BY deadline LIMIT :limit
                """)
                .param("state", state).param("now", Rows.timestamp(now)).param("limit", limit)
                .query((rs, row) -> new SagaId(rs.getObject("id", UUID.class))).list();
    }

    /** {@code Applied} is settled in the transition that reaches it, so it is never stored. */
    private static SagaState stored(Saga saga) {
        if (saga.state() instanceof SagaState.Applied) {
            throw new IllegalStateException("Saga " + saga.id() + " is in the transient Applied state");
        }
        return saga.state();
    }

    private static Saga map(java.sql.ResultSet rs) throws java.sql.SQLException {
        SagaState state = PaymentAllocationSaga.restore(rs.getString("state"), rs.getString("step"),
                rs.getInt("attempts"));
        return new Saga(new SagaId(rs.getObject("id", UUID.class)),
                new PaymentId(rs.getObject("payment_id", UUID.class)), state, Rows.instant(rs, "deadline"),
                rs.getLong("version"));
    }
}
