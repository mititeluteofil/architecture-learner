package dev.architecturelearner.loanservicing.loan.application.port.out;

import java.math.BigDecimal;
import java.util.Currency;
import java.util.Optional;

/** Rate to convert one unit of {@code from} into {@code to} (ADR-0001). Empty when none is available. */
public interface ExchangeRates {

    Optional<BigDecimal> rate(Currency from, Currency to);
}
