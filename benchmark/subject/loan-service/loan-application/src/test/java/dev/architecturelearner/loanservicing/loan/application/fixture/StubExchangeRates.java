package dev.architecturelearner.loanservicing.loan.application.fixture;

import dev.architecturelearner.loanservicing.loan.application.port.out.ExchangeRates;

import java.math.BigDecimal;
import java.util.Currency;

public final class StubExchangeRates implements ExchangeRates {

    private final BigDecimal rate;
    private int calls;

    public StubExchangeRates(BigDecimal rate) {
        this.rate = rate;
    }

    @Override
    public BigDecimal rate(Currency from, Currency to) {
        calls++;
        return rate;
    }

    public int calls() {
        return calls;
    }
}
