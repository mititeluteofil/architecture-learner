package dev.architecturelearner.loanservicing.loan.bootstrap;

import dev.architecturelearner.loanservicing.loan.application.port.in.ActivateLoan;
import dev.architecturelearner.loanservicing.loan.application.port.in.ApplyPayment;
import dev.architecturelearner.loanservicing.loan.application.port.in.CloseLoan;
import dev.architecturelearner.loanservicing.loan.application.port.in.EvaluateDelinquency;
import dev.architecturelearner.loanservicing.loan.application.port.in.GetLoan;
import dev.architecturelearner.loanservicing.loan.application.port.in.OriginateLoan;
import dev.architecturelearner.loanservicing.loan.application.port.out.ExchangeRates;
import dev.architecturelearner.loanservicing.loan.application.port.out.LoanEventPublisher;
import dev.architecturelearner.loanservicing.loan.application.port.out.LoanRepository;
import dev.architecturelearner.loanservicing.loan.application.service.ActivateLoanService;
import dev.architecturelearner.loanservicing.loan.application.service.ApplyPaymentService;
import dev.architecturelearner.loanservicing.loan.application.service.CloseLoanService;
import dev.architecturelearner.loanservicing.loan.application.service.EvaluateDelinquencyService;
import dev.architecturelearner.loanservicing.loan.application.service.GetLoanService;
import dev.architecturelearner.loanservicing.loan.application.service.OriginateLoanService;
import dev.architecturelearner.loanservicing.loan.bootstrap.adapter.InMemoryLoanRepository;
import dev.architecturelearner.loanservicing.loan.bootstrap.adapter.LoggingLoanEventPublisher;
import dev.architecturelearner.loanservicing.loan.bootstrap.adapter.RejectingExchangeRates;
import dev.architecturelearner.loanservicing.loan.domain.service.DelinquencyPolicy;
import dev.architecturelearner.loanservicing.loan.web.idempotency.IdempotencyStore;
import dev.architecturelearner.loanservicing.loan.web.idempotency.InMemoryIdempotencyStore;
import org.springframework.context.annotation.Bean;
import org.springframework.context.annotation.Configuration;

import java.time.Clock;

/** Wires the use-case services and the in-memory adapters that stand in until P5. */
@Configuration(proxyBeanMethods = false)
public class UseCaseConfiguration {

    @Bean
    Clock clock() {
        return Clock.systemUTC();
    }

    @Bean
    DelinquencyPolicy delinquencyPolicy() {
        return DelinquencyPolicy.STANDARD;
    }

    @Bean
    LoanRepository loanRepository() {
        return new InMemoryLoanRepository();
    }

    @Bean
    LoanEventPublisher loanEventPublisher() {
        return new LoggingLoanEventPublisher();
    }

    @Bean
    ExchangeRates exchangeRates() {
        return new RejectingExchangeRates();
    }

    @Bean
    IdempotencyStore idempotencyStore(Clock clock) {
        return new InMemoryIdempotencyStore(clock);
    }

    @Bean
    OriginateLoan originateLoan(LoanRepository loans, LoanEventPublisher publisher) {
        return new OriginateLoanService(loans, publisher);
    }

    @Bean
    GetLoan getLoan(LoanRepository loans) {
        return new GetLoanService(loans);
    }

    @Bean
    ActivateLoan activateLoan(LoanRepository loans, LoanEventPublisher publisher, Clock clock) {
        return new ActivateLoanService(loans, publisher, clock);
    }

    @Bean
    ApplyPayment applyPayment(LoanRepository loans, LoanEventPublisher publisher, ExchangeRates rates,
                              Clock clock) {
        return new ApplyPaymentService(loans, publisher, rates, clock);
    }

    @Bean
    CloseLoan closeLoan(LoanRepository loans, LoanEventPublisher publisher, Clock clock) {
        return new CloseLoanService(loans, publisher, clock);
    }

    @Bean
    EvaluateDelinquency evaluateDelinquency(LoanRepository loans, LoanEventPublisher publisher, Clock clock,
                                            DelinquencyPolicy policy) {
        return new EvaluateDelinquencyService(loans, publisher, clock, policy);
    }
}
