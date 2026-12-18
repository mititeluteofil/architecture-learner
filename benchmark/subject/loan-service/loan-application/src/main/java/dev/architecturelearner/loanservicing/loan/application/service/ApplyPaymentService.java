package dev.architecturelearner.loanservicing.loan.application.service;

import dev.architecturelearner.loanservicing.loan.application.port.in.ApplyPayment;
import dev.architecturelearner.loanservicing.loan.application.port.out.ExchangeRates;
import dev.architecturelearner.loanservicing.loan.application.port.out.LoanEventPublisher;
import dev.architecturelearner.loanservicing.loan.application.port.out.LoanRepository;
import dev.architecturelearner.loanservicing.loan.domain.error.CurrencyMismatch;
import dev.architecturelearner.loanservicing.loan.domain.error.LoanNotFound;
import dev.architecturelearner.loanservicing.loan.domain.model.Loan;
import dev.architecturelearner.loanservicing.loan.domain.model.Money;
import dev.architecturelearner.loanservicing.loan.domain.model.PaymentApplication;

import java.math.RoundingMode;
import java.time.Clock;
import java.time.LocalDate;
import java.util.Currency;

/** On a currency mismatch: fetch the rate, convert the payment and retry once (ADR-0001). */
public final class ApplyPaymentService implements ApplyPayment {

    private final LoanRepository loans;
    private final LoanEventPublisher publisher;
    private final ExchangeRates rates;
    private final Clock clock;

    public ApplyPaymentService(LoanRepository loans, LoanEventPublisher publisher, ExchangeRates rates, Clock clock) {
        this.loans = loans;
        this.publisher = publisher;
        this.rates = rates;
        this.clock = clock;
    }

    @Override
    public PaymentApplication apply(Command command) {
        Loan loan = loans.findById(command.loanId()).orElseThrow(() -> new LoanNotFound(command.loanId().toString()));
        LocalDate today = LocalDate.now(clock);
        PaymentApplication result;
        try {
            result = loan.applyPayment(command.paymentId(), command.amount(), today);
        } catch (CurrencyMismatch mismatch) {
            Money converted = convert(command.amount(), loan.principal().currency());
            result = loan.applyPayment(command.paymentId(), converted, today);
        }
        loans.save(loan);
        publisher.publish(loan.pullEvents());
        return result;
    }

    private Money convert(Money amount, Currency target) {
        Money scaled = amount.times(rates.rate(amount.currency(), target), RoundingMode.HALF_EVEN);
        int digits = target.getDefaultFractionDigits();
        return new Money(scaled.amount().setScale(digits, RoundingMode.HALF_EVEN), target);
    }
}
