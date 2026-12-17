package dev.architecturelearner.loanservicing.payments.adapter.persistence;

import dev.architecturelearner.loanservicing.payments.application.port.out.LoanViews;
import org.springframework.jdbc.core.simple.JdbcClient;
import org.springframework.stereotype.Repository;

import java.time.Clock;
import java.time.OffsetDateTime;
import java.time.ZoneOffset;
import java.util.Currency;
import java.util.Optional;
import java.util.UUID;

/** {@code loan_view} table (ADR-0022): the loan facts payments-service learned from {@code loan.events.v1}. */
@Repository
public class JdbcLoanViews implements LoanViews {

    private final JdbcClient jdbc;
    private final Clock clock;

    public JdbcLoanViews(JdbcClient jdbc, Clock clock) {
        this.jdbc = jdbc;
        this.clock = clock;
    }

    @Override
    public void upsert(UUID loanId, String state, Currency currency) {
        Transactions.requireActive("Updating the loan view");
        jdbc.sql("""
                        INSERT INTO loan_view (loan_id, currency, state, updated_at)
                        VALUES (:loanId, :currency, :state, :now)
                        ON CONFLICT (loan_id) DO UPDATE
                           SET state = EXCLUDED.state,
                               currency = COALESCE(EXCLUDED.currency, loan_view.currency),
                               updated_at = EXCLUDED.updated_at
                        """)
                .param("loanId", loanId)
                .param("currency", currency == null ? null : currency.getCurrencyCode())
                .param("state", state)
                .param("now", OffsetDateTime.ofInstant(clock.instant(), ZoneOffset.UTC))
                .update();
    }

    @Override
    public Optional<LoanView> find(UUID loanId) {
        return jdbc.sql("SELECT loan_id, currency, state FROM loan_view WHERE loan_id = :id")
                .param("id", loanId)
                .query((rs, n) -> new LoanView(rs.getObject("loan_id", UUID.class),
                        rs.getString("currency") == null ? null : Currency.getInstance(rs.getString("currency").trim()),
                        rs.getString("state")))
                .optional();
    }
}
