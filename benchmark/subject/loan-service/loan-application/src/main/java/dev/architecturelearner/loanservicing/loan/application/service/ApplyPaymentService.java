package dev.architecturelearner.loanservicing.loan.application.service;

import dev.architecturelearner.loanservicing.loan.application.port.in.ApplyPayment;
import dev.architecturelearner.loanservicing.loan.application.port.out.ExchangeRates;
import dev.architecturelearner.loanservicing.loan.application.port.out.LoanEventPublisher;
import dev.architecturelearner.loanservicing.loan.application.port.out.LoanRepository;
import dev.architecturelearner.loanservicing.loan.domain.error.CurrencyMismatch;
import dev.architecturelearner.loanservicing.loan.domain.model.Loan;
import dev.architecturelearner.loanservicing.loan.domain.model.Money;
import dev.architecturelearner.loanservicing.loan.domain.model.PaymentApplication;

import java.math.BigDecimal;
import java.math.RoundingMode;
import java.time.Clock;
import java.time.LocalDate;
import java.util.Optional;

public final class ApplyPaymentService implements ApplyPayment {

    /** Rounding for converted payments (ADR-0004: the application layer chooses it). */
    private static final RoundingMode CONVERSION_ROUNDING = RoundingMode.HALF_EVEN;

    private final LoanRepository repository;
    private final LoanEventPublisher publisher;
    private final ExchangeRates rates;
    private final Clock clock;

    public ApplyPaymentService(LoanRepository repository, LoanEventPublisher publisher, ExchangeRates rates,
                               Clock clock) {
        this.repository = repository;
        this.publisher = publisher;
        this.rates = rates;
        this.clock = clock;
    }

    @Override
    public PaymentApplication execute(Command command) {
        Loan loan = LoanLookup.load(repository, command.loanId());
        LocalDate today = LocalDate.now(clock);
        PaymentApplication result;
        try {
            result = loan.applyPayment(command.paymentId(), command.amount(), today);
        } catch (CurrencyMismatch mismatch) {
            // ADR-0001: the domain refuses, the application fetches a rate, converts and retries once.
            Money converted = convert(command.amount(), loan, mismatch);
            result = loan.applyPayment(command.paymentId(), converted, today);
        }
        repository.save(loan);
        publisher.publish(loan.pullEvents());
        return result;
    }

    private Money convert(Money amount, Loan loan, CurrencyMismatch mismatch) {
        Optional<BigDecimal> rate = rates.rate(amount.currency(), loan.principal().currency());
        if (rate.isEmpty()) {
            throw mismatch;
        }
        return amount.convertTo(loan.principal().currency(), rate.get(), CONVERSION_ROUNDING);
    }
}
