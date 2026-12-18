package dev.architecturelearner.loanservicing.loan.adapter.persistence;

import dev.architecturelearner.loanservicing.loan.application.error.ConcurrentModification;
import dev.architecturelearner.loanservicing.loan.application.port.out.LoanRepository;
import dev.architecturelearner.loanservicing.loan.domain.model.Installment;
import dev.architecturelearner.loanservicing.loan.domain.model.Loan;
import dev.architecturelearner.loanservicing.loan.domain.model.LoanId;
import org.springframework.jdbc.core.simple.JdbcClient;

import java.math.BigDecimal;
import java.util.Currency;
import java.util.HashMap;
import java.util.List;
import java.util.Map;
import java.util.Optional;

/**
 * Stores the aggregate with explicit SQL (ADR-0017). {@code save} must run inside a transaction: the version-checked
 * update (ADR-0019) locks the loan row, and the installment rewrite and the outbox insert share its fate.
 */
public final class JdbcLoanRepository implements LoanRepository {

    private record Paid(BigDecimal principal, BigDecimal interest) {}

    private final JdbcClient jdbc;

    public JdbcLoanRepository(JdbcClient jdbc) {
        this.jdbc = jdbc;
    }

    @Override
    public Optional<Loan> findById(LoanId id) {
        Optional<Loan> header = jdbc.sql("SELECT * FROM loans WHERE id = :id").param("id", id.value())
                .query((rs, row) -> {
                    Currency currency = Currency.getInstance(rs.getString("currency").trim());
                    List<Installment> installments = jdbc
                            .sql("SELECT * FROM installments WHERE loan_id = :id ORDER BY number")
                            .param("id", id.value())
                            .query((irs, i) -> LoanRowMapper.installment(irs, currency)).list();
                    return LoanRowMapper.loan(rs, installments);
                }).optional();
        return header;
    }

    @Override
    public void save(Loan loan) {
        if (loan.storedVersion() < 0) {
            insert(loan);
        } else {
            update(loan);
        }
        writeInstallments(loan);
    }

    private void insert(Loan loan) {
        jdbc.sql("""
                INSERT INTO loans (id, borrower_id, principal_amount, currency, annual_rate, term_months,
                                   state, state_since, days_past_due, version, created_at, updated_at)
                VALUES (:id, :borrower, :principal, :currency, :rate, :term, :state, :since, :days, 0, now(), now())
                """)
                .param("id", loan.id().value())
                .param("borrower", loan.borrower().value())
                .param("principal", loan.principal().amount())
                .param("currency", loan.principal().currency().getCurrencyCode())
                .param("rate", loan.rate().annualPercent())
                .param("term", loan.term().months())
                .param("state", LoanRowMapper.stateName(loan.state()))
                .param("since", LoanRowMapper.stateSince(loan.state()))
                .param("days", LoanRowMapper.daysPastDue(loan.state()))
                .update();
    }

    private void update(Loan loan) {
        int updated = jdbc.sql("""
                UPDATE loans SET state = :state, state_since = :since, days_past_due = :days,
                                 version = version + 1, updated_at = now()
                WHERE id = :id AND version = :version
                """)
                .param("id", loan.id().value())
                .param("state", LoanRowMapper.stateName(loan.state()))
                .param("since", LoanRowMapper.stateSince(loan.state()))
                .param("days", LoanRowMapper.daysPastDue(loan.state()))
                .param("version", loan.storedVersion())
                .update();
        if (updated == 0) {
            throw new ConcurrentModification(loan.id());
        }
    }

    /** Inserts what is new and delete-and-inserts what was paid since; untouched installments are not written. */
    private void writeInstallments(Loan loan) {
        Map<Integer, Paid> stored = new HashMap<>();
        jdbc.sql("SELECT number, principal_paid, interest_paid FROM installments WHERE loan_id = :id")
                .param("id", loan.id().value())
                .query((rs, row) -> stored.put(rs.getInt("number"),
                        new Paid(rs.getBigDecimal("principal_paid"), rs.getBigDecimal("interest_paid"))))
                .list();
        for (Installment installment : loan.schedule().installments()) {
            Paid existing = stored.get(installment.number());
            if (existing != null && existing.principal().compareTo(installment.principalPaid().amount()) == 0
                    && existing.interest().compareTo(installment.interestPaid().amount()) == 0) {
                continue;
            }
            if (existing != null) {
                jdbc.sql("DELETE FROM installments WHERE loan_id = :id AND number = :number")
                        .param("id", loan.id().value()).param("number", installment.number()).update();
            }
            jdbc.sql("""
                    INSERT INTO installments (loan_id, number, due_date, principal_due, interest_due,
                                              principal_paid, interest_paid)
                    VALUES (:id, :number, :due, :principalDue, :interestDue, :principalPaid, :interestPaid)
                    """)
                    .param("id", loan.id().value())
                    .param("number", installment.number())
                    .param("due", installment.dueDate())
                    .param("principalDue", installment.principalDue().amount())
                    .param("interestDue", installment.interestDue().amount())
                    .param("principalPaid", installment.principalPaid().amount())
                    .param("interestPaid", installment.interestPaid().amount())
                    .update();
        }
    }
}
