package dev.architecturelearner.loanservicing.payments.adapter.persistence;

import dev.architecturelearner.loanservicing.payments.application.port.out.LoanViews;
import dev.architecturelearner.loanservicing.payments.domain.model.LoanId;
import org.springframework.jdbc.core.simple.JdbcClient;

import java.time.Clock;
import java.util.Currency;
import java.util.Optional;
import java.util.UUID;

/** The {@code loan_view} table (ADR-0022): a cache fed by loan events, never a source of decisions. */
public final class JdbcLoanViews implements LoanViews {

    private final JdbcClient jdbc;
    private final Clock clock;

    public JdbcLoanViews(JdbcClient jdbc, Clock clock) {
        this.jdbc = jdbc;
        this.clock = clock;
    }

    @Override
    public Optional<LoanView> find(LoanId loanId) {
        return jdbc.sql("SELECT loan_id, currency, state FROM loan_view WHERE loan_id = :id")
                .param("id", loanId.value())
                .query((rs, row) -> new LoanView(new LoanId(rs.getObject("loan_id", UUID.class)),
                        Currency.getInstance(rs.getString("currency").trim()), rs.getString("state")))
                .optional();
    }

    @Override
    public boolean upsert(LoanId loanId, Currency currency, String state) {
        var now = Rows.timestamp(clock.instant());
        if (currency != null) {
            return jdbc.sql("""
                    INSERT INTO loan_view (loan_id, currency, state, updated_at) VALUES (:id, :currency, :state, :now)
                    ON CONFLICT (loan_id) DO UPDATE SET currency = EXCLUDED.currency, state = EXCLUDED.state,
                        updated_at = EXCLUDED.updated_at
                    """)
                    .param("id", loanId.value()).param("currency", currency.getCurrencyCode())
                    .param("state", state).param("now", now).update() == 1;
        }
        return jdbc.sql("UPDATE loan_view SET state = :state, updated_at = :now WHERE loan_id = :id")
                .param("id", loanId.value()).param("state", state).param("now", now).update() == 1;
    }
}
