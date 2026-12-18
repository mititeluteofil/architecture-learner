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

import java.math.BigDecimal;
import java.math.RoundingMode;
import java.util.Currency;
import java.util.Objects;

/**
 * Applies a payment. On a currency mismatch it fetches a rate, converts and retries once (ADR-0001);
 * with no rate it rethrows the original error and saves nothing. The payment's date comes from the command.
 */
public final class ApplyPaymentService implements ApplyPayment {

    private final LoanRepository repository;
    private final LoanEventPublisher publisher;
    private final ExchangeRates exchangeRates;

    public ApplyPaymentService(LoanRepository repository, LoanEventPublisher publisher,
                               ExchangeRates exchangeRates) {
        this.repository = Objects.requireNonNull(repository, "repository");
        this.publisher = Objects.requireNonNull(publisher, "publisher");
        this.exchangeRates = Objects.requireNonNull(exchangeRates, "exchangeRates");
    }

    @Override
    public PaymentApplication handle(Command command) {
        Loan loan = repository.findById(command.loanId())
                .orElseThrow(() -> new LoanNotFound(command.loanId().value()));
        PaymentApplication result;
        try {
            result = loan.applyPayment(command.paymentId(), command.amount(), command.on());
        } catch (CurrencyMismatch mismatch) {
            Money converted = convert(command.amount(), mismatch);
            result = loan.applyPayment(command.paymentId(), converted, command.on());
        }
        repository.save(loan);
        publisher.publish(loan.pullEvents());
        return result;
    }

    private Money convert(Money amount, CurrencyMismatch mismatch) {
        Currency target = mismatch.expected();
        BigDecimal rate = exchangeRates.rate(amount.currency(), target).orElseThrow(() -> mismatch);
        BigDecimal converted = amount.amount().multiply(rate)
                .setScale(target.getDefaultFractionDigits(), RoundingMode.HALF_EVEN);
        return new Money(converted, target);
    }
}
