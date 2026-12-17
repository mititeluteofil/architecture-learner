package dev.architecturelearner.loanservicing.payments.adapter.persistence;

import dev.architecturelearner.loanservicing.payments.domain.model.Money;

import java.math.BigDecimal;
import java.sql.ResultSet;
import java.sql.SQLException;
import java.sql.Timestamp;
import java.time.Instant;
import java.util.Currency;

/** Column readers shared by the repositories. */
final class Rows {

    private Rows() {}

    /** Null when the amount column is null. The currency comes from its own column. */
    static Money money(ResultSet rs, String amountColumn, String currency) throws SQLException {
        BigDecimal amount = rs.getBigDecimal(amountColumn);
        return amount == null ? null : new Money(amount, Currency.getInstance(currency.trim()));
    }

    static Instant instant(ResultSet rs, String column) throws SQLException {
        Timestamp timestamp = rs.getTimestamp(column);
        return timestamp == null ? null : timestamp.toInstant();
    }

    static Timestamp timestamp(Instant instant) {
        return instant == null ? null : Timestamp.from(instant);
    }
}
