package dev.architecturelearner.loanservicing.loan.application.port.out;

import java.math.BigDecimal;
import java.util.Currency;

public interface ExchangeRates {

    /** Units of {@code to} per one unit of {@code from}. */
    BigDecimal rate(Currency from, Currency to);
}
