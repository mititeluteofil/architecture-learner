package dev.architecturelearner.loanservicing.payments.adapter.persistence;

import dev.architecturelearner.loanservicing.payments.application.error.ConcurrentModification;
import dev.architecturelearner.loanservicing.payments.application.port.out.SagaRepository;
import dev.architecturelearner.loanservicing.payments.domain.model.Money;
import dev.architecturelearner.loanservicing.payments.domain.model.RejectionReason;
import dev.architecturelearner.loanservicing.payments.domain.saga.PaymentAllocationSaga;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaState;
import org.springframework.jdbc.core.simple.JdbcClient;
import org.springframework.stereotype.Repository;

import java.math.BigDecimal;
import java.sql.ResultSet;
import java.sql.SQLException;
import java.time.Clock;
import java.time.Instant;
import java.time.OffsetDateTime;
import java.time.ZoneOffset;
import java.util.Currency;
import java.util.List;
import java.util.Optional;
import java.util.UUID;

/**
 * {@code payment_sagas} table (ADR-0023). The state is stored as its name plus the columns that state needs; the
 * {@code version} column is the optimistic lock. A saga is only ever written inside the use case's transaction.
 */
@Repository
public class JdbcSagaRepository implements SagaRepository {

    private static final String SELECT = """
            SELECT s.id, s.payment_id, s.state, s.attempts, s.deadline, s.version, s.command_id, s.applied,
                   s.excess, s.refunded, s.reason, p.loan_id, p.amount, p.currency
              FROM payment_sagas s JOIN payments p ON p.id = s.payment_id
            """;

    private final JdbcClient jdbc;
    private final Clock clock;

    public JdbcSagaRepository(JdbcClient jdbc, Clock clock) {
        this.jdbc = jdbc;
        this.clock = clock;
    }

    @Override
    public void save(PaymentAllocationSaga saga) {
        Transactions.requireActive("Saving a saga");
        SagaState state = saga.state();
        Columns c = Columns.of(state, saga.amount().currency());
        OffsetDateTime now = OffsetDateTime.ofInstant(clock.instant(), ZoneOffset.UTC);
        int rows;
        if (saga.version() == 0) {
            rows = jdbc.sql("""
                            INSERT INTO payment_sagas (id, payment_id, state, step, attempts, deadline, version,
                                   command_id, applied, excess, refunded, reason, created_at, updated_at)
                            VALUES (:id, :paymentId, :state, :step, :attempts, :deadline, 1,
                                   :commandId, :applied, :excess, :refunded, :reason, :now, :now)
                            """)
                    .params(c.params(saga, now)).update();
        } else {
            rows = jdbc.sql("""
                            UPDATE payment_sagas
                               SET state = :state, step = :step, attempts = :attempts, deadline = :deadline,
                                   command_id = :commandId, applied = :applied, excess = :excess,
                                   refunded = :refunded, reason = :reason, updated_at = :now,
                                   version = version + 1
                             WHERE id = :id AND version = :version
                            """)
                    .params(c.params(saga, now)).param("version", saga.version()).update();
        }
        if (rows != 1) {
            throw new ConcurrentModification(saga.id());
        }
    }

    @Override
    public Optional<PaymentAllocationSaga> findById(UUID id) {
        return jdbc.sql(SELECT + " WHERE s.id = :id").param("id", id).query(this::map).optional();
    }

    @Override
    public Optional<PaymentAllocationSaga> findByPaymentId(UUID paymentId) {
        return jdbc.sql(SELECT + " WHERE s.payment_id = :id").param("id", paymentId).query(this::map).optional();
    }

    @Override
    public List<PaymentAllocationSaga> lockTimedOut(Instant now, int limit) {
        Transactions.requireActive("Locking timed-out sagas");
        return jdbc.sql(SELECT + """
                         WHERE s.state = 'AWAITING_LOAN' AND s.deadline <= :now
                         ORDER BY s.deadline
                         LIMIT :limit
                           FOR UPDATE OF s SKIP LOCKED
                        """)
                .param("now", OffsetDateTime.ofInstant(now, ZoneOffset.UTC))
                .param("limit", limit)
                .query(this::map).list();
    }

    private PaymentAllocationSaga map(ResultSet rs, int row) throws SQLException {
        Currency currency = Currency.getInstance(rs.getString("currency").trim());
        Money amount = new Money(rs.getBigDecimal("amount"), currency);
        SagaState state = switch (rs.getString("state")) {
            case "RECEIVED" -> new SagaState.Received();
            case "AWAITING_LOAN" -> new SagaState.AwaitingLoan(rs.getObject("command_id", UUID.class),
                    rs.getInt("attempts"), rs.getObject("deadline", OffsetDateTime.class).toInstant());
            case "APPLIED" -> new SagaState.Applied(money(rs, "applied", currency), money(rs, "excess", currency));
            case "REFUND_PENDING" -> {
                String reason = rs.getString("reason");
                UUID id = rs.getObject("id", UUID.class);
                yield new SagaState.RefundPending(PaymentAllocationSaga.refundIdOf(id), money(rs, "refunded", currency),
                        money(rs, "applied", currency), reason == null ? null : RejectionReason.valueOf(reason));
            }
            case "COMPLETED" -> new SagaState.Completed(money(rs, "applied", currency), money(rs, "refunded", currency));
            case "REFUNDED" -> new SagaState.Refunded(money(rs, "refunded", currency),
                    RejectionReason.valueOf(rs.getString("reason")));
            case "FAILED" -> new SagaState.Failed(rs.getString("reason"));
            default -> throw new IllegalStateException("Unknown saga state " + rs.getString("state"));
        };
        return PaymentAllocationSaga.reconstitute(rs.getObject("id", UUID.class), rs.getObject("payment_id", UUID.class),
                rs.getObject("loan_id", UUID.class), amount, state, rs.getLong("version"));
    }

    private static Money money(ResultSet rs, String column, Currency currency) throws SQLException {
        BigDecimal value = rs.getBigDecimal(column);
        return new Money(value == null ? BigDecimal.ZERO : value, currency);
    }

    /** The columns one state uses; the rest stay null. */
    private record Columns(String state, String step, int attempts, Instant deadline, UUID commandId, BigDecimal applied,
                           BigDecimal excess, BigDecimal refunded, String reason) {

        static Columns of(SagaState state, Currency currency) {
            String name = state.stateName();
            String step = state.step();
            return switch (state) {
                case SagaState.Received s -> new Columns(name, step, 0, null, null, null, null, null, null);
                case SagaState.AwaitingLoan s ->
                        new Columns(name, step, s.attempts(), s.deadline(), s.commandId(), null, null, null, null);
                case SagaState.Applied s ->
                        new Columns(name, step, 0, null, null, s.applied().amount(), s.excess().amount(), null, null);
                case SagaState.RefundPending s -> new Columns(name, step, 0, null, null, s.applied().amount(), null,
                        s.refundAmount().amount(), s.reason() == null ? null : s.reason().name());
                case SagaState.Completed s ->
                        new Columns(name, step, 0, null, null, s.applied().amount(), null, s.refunded().amount(), null);
                case SagaState.Refunded s ->
                        new Columns(name, step, 0, null, null, null, null, s.refunded().amount(), s.reason().name());
                case SagaState.Failed s -> new Columns(name, step, 0, null, null, null, null, null, s.cause());
            };
        }

        java.util.Map<String, Object> params(PaymentAllocationSaga saga, OffsetDateTime now) {
            java.util.Map<String, Object> map = new java.util.HashMap<>();
            map.put("id", saga.id());
            map.put("paymentId", saga.paymentId());
            map.put("state", state);
            map.put("step", step);
            map.put("attempts", attempts);
            map.put("deadline", deadline == null ? null : OffsetDateTime.ofInstant(deadline, ZoneOffset.UTC));
            map.put("commandId", commandId);
            map.put("applied", applied);
            map.put("excess", excess);
            map.put("refunded", refunded);
            map.put("reason", reason);
            map.put("now", now);
            return map;
        }
    }
}
