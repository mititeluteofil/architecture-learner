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

/** Hand-written mapping between the {@code loans}/{@code installments} rows and the aggregate (ADR-0017). */
final class LoanRowMapper {

    static final String DRAFT = "DRAFT";
    static final String ACTIVE = "ACTIVE";
    static final String DELINQUENT = "DELINQUENT";
    static final String PAID_IN_FULL = "PAID_IN_FULL";
    static final String CLOSED = "CLOSED";

    /** Columns of {@code loans} read back; the installments come from a second query. */
    record Header(UUID id, UUID borrowerId, BigDecimal principal, Currency currency, BigDecimal annualRate,
                  int termMonths, String state, LocalDate stateSince, Integer daysPastDue, long version) {
    }

    private LoanRowMapper() {
    }

    static Header header(ResultSet rs, int rowNum) throws SQLException {
        return new Header(
                rs.getObject("id", UUID.class),
                rs.getObject("borrower_id", UUID.class),
                rs.getBigDecimal("principal_amount"),
                Currency.getInstance(rs.getString("currency").trim()),
                rs.getBigDecimal("annual_rate"),
                rs.getInt("term_months"),
                rs.getString("state"),
                rs.getObject("state_since", LocalDate.class),
                rs.getObject("days_past_due", Integer.class),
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

    static Loan toLoan(Header row, List<Installment> installments) {
        return Loan.reconstitute(
                new LoanId(row.id()),
                new BorrowerId(row.borrowerId()),
                new Money(row.principal(), row.currency()),
                new InterestRate(rateFromColumn(row.annualRate())),
                new Term(row.termMonths()),
                new RepaymentSchedule(installments),
                state(row),
                row.version());
    }

    /** The column has 4 decimals; the domain value was entered without the padding (6, not 6.0000). */
    static BigDecimal rateFromColumn(BigDecimal stored) {
        BigDecimal stripped = stored.stripTrailingZeros();
        return stripped.scale() < 0 ? stripped.setScale(0) : stripped;
    }

    /** Postgres would round a longer rate silently, so such a rate is a client error instead. */
    static BigDecimal rateForColumn(BigDecimal rate) {
        if (rate.stripTrailingZeros().scale() > 4) {
            throw new IllegalArgumentException("Interest rate has more than 4 decimals: " + rate.toPlainString());
        }
        return rate;
    }

    static String stateName(LoanState state) {
        return switch (state) {
            case Draft d -> DRAFT;
            case Active a -> ACTIVE;
            case Delinquent d -> DELINQUENT;
            case PaidInFull p -> PAID_IN_FULL;
            case Closed c -> CLOSED;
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

    private static LoanState state(Header row) {
        return switch (row.state()) {
            case DRAFT -> new Draft();
            case ACTIVE -> new Active(row.stateSince());
            case DELINQUENT -> new Delinquent(row.stateSince(), row.daysPastDue());
            case PAID_IN_FULL -> new PaidInFull(row.stateSince());
            case CLOSED -> new Closed(row.stateSince());
            default -> throw new IllegalStateException("Unknown loan state '" + row.state() + "' for loan " + row.id());
        };
    }
}
