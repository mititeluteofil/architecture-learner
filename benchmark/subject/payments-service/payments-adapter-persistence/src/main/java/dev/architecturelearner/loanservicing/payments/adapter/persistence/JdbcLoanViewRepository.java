package dev.architecturelearner.loanservicing.payments.adapter.persistence;

import dev.architecturelearner.loanservicing.payments.application.port.out.LoanViewRepository;
import dev.architecturelearner.loanservicing.payments.domain.model.LoanId;
import dev.architecturelearner.loanservicing.payments.domain.model.LoanView;
import org.springframework.jdbc.core.simple.JdbcClient;

import java.time.Instant;
import java.util.Optional;
import java.util.UUID;

/** {@code loan_view}: what payments-service learned about loans from loan.events.v1 (ADR-0022). */
public final class JdbcLoanViewRepository implements LoanViewRepository {

    private final JdbcClient jdbc;

    public JdbcLoanViewRepository(JdbcClient jdbc) {
        this.jdbc = jdbc;
    }

    @Override
    public void upsert(LoanId loanId, String currency, String state, Instant at) {
        jdbc.sql("""
                INSERT INTO loan_view (loan_id, currency, state, updated_at)
                VALUES (:loan, :currency, :state, :at)
                ON CONFLICT (loan_id) DO UPDATE
                   SET currency = COALESCE(EXCLUDED.currency, loan_view.currency),
                       state = EXCLUDED.state, updated_at = EXCLUDED.updated_at
                 WHERE loan_view.updated_at <= EXCLUDED.updated_at
                """)
            .param("loan", loanId.value())
            .param("currency", currency)
            .param("state", state)
            .param("at", Rows.timestamp(at))
            .update();
    }

    @Override
    public Optional<LoanView> find(LoanId loanId) {
        return jdbc.sql("SELECT loan_id, currency, state, updated_at FROM loan_view WHERE loan_id = :loan")
            .param("loan", loanId.value())
            .query((rs, n) -> new LoanView(new LoanId(rs.getObject("loan_id", UUID.class)), rs.getString("currency"),
                rs.getString("state"), Rows.instant(rs, "updated_at")))
            .optional();
    }
}
