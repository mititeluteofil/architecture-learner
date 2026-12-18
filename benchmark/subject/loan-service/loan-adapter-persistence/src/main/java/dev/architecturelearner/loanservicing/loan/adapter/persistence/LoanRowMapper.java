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

/** Hand-written mapping between rows and the aggregate (ADR-0017). */
final class LoanRowMapper {

    private LoanRowMapper() {}

    static Loan loan(ResultSet rs, List<Installment> installments) throws SQLException {
        Currency currency = Currency.getInstance(rs.getString("currency").trim());
        return Loan.restore(
                new LoanId(rs.getObject("id", UUID.class)),
                new BorrowerId(rs.getObject("borrower_id", UUID.class)),
                new Money(rs.getBigDecimal("principal_amount"), currency),
                new InterestRate(rate(rs.getBigDecimal("annual_rate"))),
                new Term(rs.getInt("term_months")),
                new RepaymentSchedule(installments),
                state(rs.getString("state"), rs.getObject("state_since", LocalDate.class),
                        rs.getObject("days_past_due", Integer.class)),
                rs.getLong("version"));
    }

    static Installment installment(ResultSet rs, Currency currency) throws SQLException {
        return new Installment(rs.getInt("number"), rs.getObject("due_date", LocalDate.class),
                new Money(rs.getBigDecimal("principal_due"), currency),
                new Money(rs.getBigDecimal("interest_due"), currency),
                new Money(rs.getBigDecimal("principal_paid"), currency),
                new Money(rs.getBigDecimal("interest_paid"), currency));
    }

    /** The column pads to four decimals; {@code 12.0000} comes back as {@code 12}. */
    static BigDecimal rate(BigDecimal stored) {
        BigDecimal stripped = stored.stripTrailingZeros();
        return stripped.scale() < 0 ? stripped.setScale(0) : stripped;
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

    static Integer daysPastDue(LoanState state) {
        return state instanceof Delinquent d ? d.daysPastDue() : null;
    }

    static LoanState state(String name, LocalDate since, Integer daysPastDue) {
        return switch (name) {
            case "DRAFT" -> new Draft();
            case "ACTIVE" -> new Active(since);
            case "DELINQUENT" -> new Delinquent(since, daysPastDue);
            case "PAID_IN_FULL" -> new PaidInFull(since);
            case "CLOSED" -> new Closed(since);
            default -> throw new IllegalStateException("Unknown loan state " + name);
        };
    }
}
