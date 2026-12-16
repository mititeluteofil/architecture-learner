package dev.architecturelearner.loanservicing.loan.bootstrap.adapter;

import dev.architecturelearner.loanservicing.loan.application.port.out.ExchangeRates;
import dev.architecturelearner.loanservicing.loan.domain.error.InvalidAmount;

import java.math.BigDecimal;
import java.util.Currency;

/** No rates source exists yet, so every conversion is refused (HTTP 422 via InvalidAmount). */
public final class RejectingExchangeRates implements ExchangeRates {

    @Override
    public BigDecimal rate(Currency from, Currency to) {
        throw new InvalidAmount("No exchange rate available from " + from.getCurrencyCode()
            + " to " + to.getCurrencyCode());
    }
}
