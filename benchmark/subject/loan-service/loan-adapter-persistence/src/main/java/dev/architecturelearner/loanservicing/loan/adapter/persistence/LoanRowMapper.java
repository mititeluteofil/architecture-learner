package dev.architecturelearner.loanservicing.loan.adapter.persistence;

import dev.architecturelearner.loanservicing.loan.domain.model.Active;
import dev.architecturelearner.loanservicing.loan.domain.model.BorrowerId;
import dev.architecturelearner.loanservicing.loan.domain.model.Closed;
import dev.architecturelearner.loanservicing.loan.domain.model.Delinquent;
import dev.architecturelearner.loanservicing.loan.domain.model.Draft;
import dev.architecturelearner.loanservicing.loan.domain.model.Installment;
import dev.architecturelearner.loanservicing.loan.domain.model.InterestRate;
import dev.architecturelearner.loanservicing.loan.domain.model.Loan;
import dev.architecturelearner.loanservicing.loan.domain.model.LoanId;
import dev.architecturelearner.loanservicing.loan.domain.model.LoanState;
import dev.architecturelearner.loanservicing.loan.domain.model.Money;
import dev.architecturelearner.loanservicing.loan.domain.model.PaidInFull;
import dev.architecturelearner.loanservicing.loan.domain.model.RepaymentSchedule;
import dev.architecturelearner.loanservicing.loan.domain.model.Term;

import java.math.BigDecimal;
import java.sql.ResultSet;
import java.sql.SQLException;
import java.time.LocalDate;
import java.util.Currency;
import java.util.List;
import java.util.UUID;

/** Hand-written mapping between {@code loans}/{@code installments} rows and the aggregate (ADR-0017). */
final class LoanRowMapper {

    static final String LOAN_COLUMNS = "id, borrower_id, principal_amount, currency, annual_rate, term_months, "
        + "state, state_since, days_past_due, version";
    static final String INSTALLMENT_COLUMNS = "number, due_date, principal_due, interest_due, principal_paid, "
        + "interest_paid";

    private LoanRowMapper() {
    }

    /** The {@code loans} columns; the installments come from a second query. */
    record LoanRow(LoanId id, BorrowerId borrower, Money principal, InterestRate rate, Term term,
                   LoanState state, long version) {

        Loan toLoan(List<Installment> installments) {
            return Loan.rehydrate(id, borrower, principal, rate, term, new RepaymentSchedule(installments),
                state, version);
        }
    }

    static LoanRow loanRow(ResultSet rs) throws SQLException {
        Currency currency = Currency.getInstance(rs.getString("currency").trim());
        BigDecimal rate = rs.getBigDecimal("annual_rate").stripTrailingZeros();
        return new LoanRow(
            new LoanId(rs.getObject("id", UUID.class)),
            new BorrowerId(rs.getObject("borrower_id", UUID.class)),
            new Money(rs.getBigDecimal("principal_amount"), currency),
            new InterestRate(rate.scale() < 0 ? rate.setScale(0) : rate),
            new Term(rs.getInt("term_months")),
            state(rs.getString("state"), rs.getObject("state_since", LocalDate.class), rs.getInt("days_past_due")),
            rs.getLong("version"));
    }

    static Installment installment(ResultSet rs, Currency currency) throws SQLException {
        return new Installment(
            rs.getInt("number"),
            rs.getObject("due_date", LocalDate.class),
            new Money(rs.getBigDecimal("principal_due"), currency),
            new Money(rs.getBigDecimal("interest_due"), currency),
            new Money(rs.getBigDecimal("principal_paid"), currency),
            new Money(rs.getBigDecimal("interest_paid"), currency));
    }

    static String stateName(LoanState state) {
        return switch (state) {
            case Draft d -> "DRAFT";
            case Active a -> "ACTIVE";
            case Delinquent d -> "DELINQUENT";
            case PaidInFull p -> "PAID_IN_FULL";
            case Closed c -> "CLOSED";
        };
    }

    static LocalDate stateSince(LoanState state) {
        return switch (state) {
            case Draft d -> null;
            case Active a -> a.since();
            case Delinquent d -> d.since();
            case PaidInFull p -> p.on();
            case Closed c -> c.on();
        };
    }

    static int daysPastDue(LoanState state) {
        return state instanceof Delinquent d ? d.daysPastDue() : 0;
    }

    private static LoanState state(String name, LocalDate since, int daysPastDue) {
        return switch (name) {
            case "DRAFT" -> new Draft();
            case "ACTIVE" -> new Active(since);
            case "DELINQUENT" -> new Delinquent(since, daysPastDue);
            case "PAID_IN_FULL" -> new PaidInFull(since);
            case "CLOSED" -> new Closed(since);
            default -> throw new IllegalStateException("Unknown loan state in database: " + name);
        };
    }
}
