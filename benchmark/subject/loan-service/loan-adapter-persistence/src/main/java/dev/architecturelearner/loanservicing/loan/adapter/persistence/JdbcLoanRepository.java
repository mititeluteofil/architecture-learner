package dev.architecturelearner.loanservicing.loan.adapter.persistence;

import dev.architecturelearner.loanservicing.loan.application.port.out.LoanRepository;
import dev.architecturelearner.loanservicing.loan.domain.error.ConcurrentModification;
import dev.architecturelearner.loanservicing.loan.domain.model.Installment;
import dev.architecturelearner.loanservicing.loan.domain.model.Loan;
import dev.architecturelearner.loanservicing.loan.domain.model.LoanId;
import org.springframework.jdbc.core.simple.JdbcClient;

import java.time.Clock;
import java.time.OffsetDateTime;
import java.util.HashMap;
import java.util.List;
import java.util.Map;
import java.util.Optional;

/**
 * Explicit SQL over {@link JdbcClient} (ADR-0017). Saving upserts {@code loans} with a version check (ADR-0019),
 * then deletes and re-inserts the installments that changed. It must run inside the caller's transaction.
 * Stored versions start at 1; a freshly originated loan still carries version 0.
 */
public final class JdbcLoanRepository implements LoanRepository {

    private static final String UPSERT = """
        INSERT INTO loans (id, borrower_id, principal_amount, currency, annual_rate, term_months, state,
                           state_since, days_past_due, version, created_at, updated_at)
        VALUES (:id, :borrower, :principal, :currency, :rate, :term, :state, :since, :days, 1, :now, :now)
        ON CONFLICT (id) DO UPDATE
           SET state = EXCLUDED.state, state_since = EXCLUDED.state_since,
               days_past_due = EXCLUDED.days_past_due, version = loans.version + 1,
               updated_at = EXCLUDED.updated_at
         WHERE loans.version = :expected
        """;

    private static final String INSERT_INSTALLMENT = """
        INSERT INTO installments (loan_id, number, due_date, principal_due, interest_due, principal_paid,
                                  interest_paid)
        VALUES (:loan, :number, :due, :principalDue, :interestDue, :principalPaid, :interestPaid)
        """;

    private final JdbcClient jdbc;
    private final Clock clock;

    public JdbcLoanRepository(JdbcClient jdbc, Clock clock) {
        this.jdbc = jdbc;
        this.clock = clock;
    }

    @Override
    public Optional<Loan> findById(LoanId id) {
        return jdbc.sql("SELECT " + LoanRowMapper.LOAN_COLUMNS + " FROM loans WHERE id = :id")
            .param("id", id.value())
            .query((rs, row) -> LoanRowMapper.loanRow(rs))
            .optional()
            .map(row -> row.toLoan(installments(id, row.principal().currency())));
    }

    @Override
    public void save(Loan loan) {
        var state = loan.state();
        int updated = jdbc.sql(UPSERT)
            .param("id", loan.id().value())
            .param("borrower", loan.borrower().value())
            .param("principal", loan.principal().amount())
            .param("currency", loan.principal().currency().getCurrencyCode())
            .param("rate", loan.rate().annualPercent())
            .param("term", loan.term().months())
            .param("state", LoanRowMapper.stateName(state))
            .param("since", LoanRowMapper.stateSince(state))
            .param("days", LoanRowMapper.daysPastDue(state))
            .param("now", OffsetDateTime.now(clock))
            .param("expected", loan.version())
            .update();
        if (updated == 0) {
            throw new ConcurrentModification(loan.id().toString(), loan.version());
        }
        saveInstallments(loan);
        loan.markPersisted(loan.version() + 1);
    }

    private List<Installment> installments(LoanId id, java.util.Currency currency) {
        return jdbc.sql("SELECT " + LoanRowMapper.INSTALLMENT_COLUMNS
                + " FROM installments WHERE loan_id = :id ORDER BY number")
            .param("id", id.value())
            .query((rs, row) -> LoanRowMapper.installment(rs, currency))
            .list();
    }

    private void saveInstallments(Loan loan) {
        Map<Integer, Installment> stored = new HashMap<>();
        installments(loan.id(), loan.principal().currency()).forEach(i -> stored.put(i.number(), i));
        for (Installment installment : loan.schedule().installments()) {
            Installment existing = stored.remove(installment.number());
            if (installment.equals(existing)) {
                continue;
            }
            if (existing != null) {
                deleteInstallment(loan.id(), installment.number());
            }
            insertInstallment(loan.id(), installment);
        }
        stored.keySet().forEach(number -> deleteInstallment(loan.id(), number));
    }

    private void deleteInstallment(LoanId id, int number) {
        jdbc.sql("DELETE FROM installments WHERE loan_id = :loan AND number = :number")
            .param("loan", id.value())
            .param("number", number)
            .update();
    }

    private void insertInstallment(LoanId id, Installment installment) {
        jdbc.sql(INSERT_INSTALLMENT)
            .param("loan", id.value())
            .param("number", installment.number())
            .param("due", installment.dueDate())
            .param("principalDue", installment.principalDue().amount())
            .param("interestDue", installment.interestDue().amount())
            .param("principalPaid", installment.principalPaid().amount())
            .param("interestPaid", installment.interestPaid().amount())
            .update();
    }
}
