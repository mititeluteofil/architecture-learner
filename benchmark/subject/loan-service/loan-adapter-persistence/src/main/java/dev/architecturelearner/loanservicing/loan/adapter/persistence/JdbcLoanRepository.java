package dev.architecturelearner.loanservicing.loan.adapter.persistence;

import dev.architecturelearner.loanservicing.loan.application.error.ConcurrentModification;
import dev.architecturelearner.loanservicing.loan.application.port.out.LoanRepository;
import dev.architecturelearner.loanservicing.loan.domain.model.Installment;
import dev.architecturelearner.loanservicing.loan.domain.model.Loan;
import dev.architecturelearner.loanservicing.loan.domain.model.LoanId;
import org.springframework.jdbc.core.simple.JdbcClient;
import org.springframework.stereotype.Repository;

import java.util.Currency;
import java.util.HashMap;
import java.util.List;
import java.util.Map;
import java.util.Optional;
import java.util.UUID;

/**
 * {@code JdbcClient} with explicit SQL (ADR-0017). Saving is one upsert guarded by the version (ADR-0019), then
 * a delete and insert of the installments that changed. Version 0 means never saved; the first insert stores 1.
 * {@link #save} must run inside the use case's transaction.
 */
@Repository
public class JdbcLoanRepository implements LoanRepository {

    private static final String UPSERT = """
            INSERT INTO loans (id, borrower_id, principal_amount, currency, annual_rate, term_months,
                               state, state_since, days_past_due, version, created_at, updated_at)
            VALUES (:id, :borrowerId, :principal, :currency, :rate, :termMonths,
                    :state, :stateSince, :daysPastDue, 1, now(), now())
            ON CONFLICT (id) DO UPDATE
               SET state = EXCLUDED.state,
                   state_since = EXCLUDED.state_since,
                   days_past_due = EXCLUDED.days_past_due,
                   version = loans.version + 1,
                   updated_at = EXCLUDED.updated_at
             WHERE loans.version = :version
            """;

    private static final String SELECT_LOAN = """
            SELECT id, borrower_id, principal_amount, currency, annual_rate, term_months, state, state_since,
                   days_past_due, version
              FROM loans WHERE id = :id
            """;

    private static final String SELECT_INSTALLMENTS = """
            SELECT number, due_date, principal_due, interest_due, principal_paid, interest_paid
              FROM installments WHERE loan_id = :id ORDER BY number
            """;

    private static final String INSERT_INSTALLMENT = """
            INSERT INTO installments (loan_id, number, due_date, principal_due, interest_due,
                                      principal_paid, interest_paid)
            VALUES (:loanId, :number, :dueDate, :principalDue, :interestDue, :principalPaid, :interestPaid)
            """;

    private final JdbcClient jdbc;

    public JdbcLoanRepository(JdbcClient jdbc) {
        this.jdbc = jdbc;
    }

    @Override
    public Optional<Loan> findById(LoanId id) {
        Optional<LoanRowMapper.Header> header = jdbc.sql(SELECT_LOAN)
                .param("id", id.value())
                .query(LoanRowMapper::header)
                .optional();
        return header.map(row -> LoanRowMapper.toLoan(row, installments(id.value(), row.currency())));
    }

    @Override
    public void save(Loan loan) {
        Transactions.requireActive("Saving a loan");
        UUID id = loan.id().value();
        int rows = jdbc.sql(UPSERT)
                .param("id", id)
                .param("borrowerId", loan.borrower().value())
                .param("principal", loan.principal().amount())
                .param("currency", loan.principal().currency().getCurrencyCode())
                .param("rate", LoanRowMapper.rateForColumn(loan.rate().annualPercent()))
                .param("termMonths", loan.term().months())
                .param("state", LoanRowMapper.stateName(loan.state()))
                .param("stateSince", LoanRowMapper.stateSince(loan.state()))
                .param("daysPastDue", LoanRowMapper.daysPastDue(loan.state()))
                .param("version", loan.version())
                .update();
        if (rows != 1) {
            throw new ConcurrentModification(id);
        }
        saveInstallments(loan);
    }

    private void saveInstallments(Loan loan) {
        UUID id = loan.id().value();
        Map<Integer, Installment> stored = loan.version() == 0 ? Map.of() : storedInstallments(id, loan);
        for (Installment installment : loan.schedule().installments()) {
            Installment existing = stored.get(installment.number());
            if (installment.equals(existing)) {
                continue;
            }
            if (existing != null) {
                jdbc.sql("DELETE FROM installments WHERE loan_id = :id AND number = :number")
                        .param("id", id)
                        .param("number", installment.number())
                        .update();
            }
            jdbc.sql(INSERT_INSTALLMENT)
                    .param("loanId", id)
                    .param("number", installment.number())
                    .param("dueDate", installment.dueDate())
                    .param("principalDue", installment.principalDue().amount())
                    .param("interestDue", installment.interestDue().amount())
                    .param("principalPaid", installment.principalPaid().amount())
                    .param("interestPaid", installment.interestPaid().amount())
                    .update();
        }
    }

    private Map<Integer, Installment> storedInstallments(UUID id, Loan loan) {
        Map<Integer, Installment> byNumber = new HashMap<>();
        for (Installment installment : installments(id, loan.principal().currency())) {
            byNumber.put(installment.number(), installment);
        }
        return byNumber;
    }

    private List<Installment> installments(UUID id, Currency currency) {
        return jdbc.sql(SELECT_INSTALLMENTS)
                .param("id", id)
                .query((rs, n) -> LoanRowMapper.installment(rs, currency))
                .list();
    }
}
