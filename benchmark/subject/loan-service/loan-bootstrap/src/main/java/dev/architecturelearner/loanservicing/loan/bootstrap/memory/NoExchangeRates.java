package dev.architecturelearner.loanservicing.loan.bootstrap.memory;

import dev.architecturelearner.loanservicing.loan.application.port.out.ExchangeRates;

import java.math.BigDecimal;
import java.util.Currency;
import java.util.Optional;

/** No rates are available, so a payment in another currency is refused with 422 (ADR-0001). */
public final class NoExchangeRates implements ExchangeRates {

    @Override
    public Optional<BigDecimal> rate(Currency from, Currency to) {
        return Optional.empty();
    }
}
