package dev.architecturelearner.loanservicing.loan.application.port.out;

import java.math.BigDecimal;
import java.util.Currency;
import java.util.Optional;

/** Conversion rate for ADR-0001's fetch-convert-retry; empty when no rate is available. */
public interface ExchangeRates {

    /** Units of {@code to} for one unit of {@code from}. */
    Optional<BigDecimal> rate(Currency from, Currency to);
}
