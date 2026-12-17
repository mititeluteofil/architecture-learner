package dev.architecturelearner.loanservicing.loan.bootstrap;

import dev.architecturelearner.loanservicing.loan.adapter.web.WebAdapterConfiguration;
import dev.architecturelearner.loanservicing.loan.application.port.in.ActivateLoan;
import dev.architecturelearner.loanservicing.loan.application.port.in.ApplyPayment;
import dev.architecturelearner.loanservicing.loan.application.port.in.CloseLoan;
import dev.architecturelearner.loanservicing.loan.application.port.in.EvaluateDelinquency;
import dev.architecturelearner.loanservicing.loan.application.port.in.GetLoan;
import dev.architecturelearner.loanservicing.loan.application.port.in.OriginateLoan;
import dev.architecturelearner.loanservicing.loan.application.port.out.ExchangeRates;
import dev.architecturelearner.loanservicing.loan.application.port.out.IdempotencyStore;
import dev.architecturelearner.loanservicing.loan.application.port.out.LoanEventPublisher;
import dev.architecturelearner.loanservicing.loan.application.port.out.LoanRepository;
import dev.architecturelearner.loanservicing.loan.application.service.ActivateLoanService;
import dev.architecturelearner.loanservicing.loan.application.service.ApplyPaymentService;
import dev.architecturelearner.loanservicing.loan.application.service.CloseLoanService;
import dev.architecturelearner.loanservicing.loan.application.service.EvaluateDelinquencyService;
import dev.architecturelearner.loanservicing.loan.application.service.GetLoanService;
import dev.architecturelearner.loanservicing.loan.application.service.OriginateLoanService;
import dev.architecturelearner.loanservicing.loan.bootstrap.memory.InMemoryIdempotencyStore;
import dev.architecturelearner.loanservicing.loan.bootstrap.memory.InMemoryLoanRepository;
import dev.architecturelearner.loanservicing.loan.bootstrap.memory.LoggingEventPublisher;
import dev.architecturelearner.loanservicing.loan.bootstrap.memory.NoExchangeRates;
import dev.architecturelearner.loanservicing.loan.domain.service.DelinquencyPolicy;
import org.springframework.context.annotation.Bean;
import org.springframework.context.annotation.Configuration;
import org.springframework.context.annotation.Import;

import java.time.Clock;
import java.time.Duration;

/** Wires the framework-free use-case services and, until P5, the in-memory adapters. */
@Configuration(proxyBeanMethods = false)
@Import(WebAdapterConfiguration.class)
public class UseCaseConfiguration {

    /** ADR-0015: keys expire after 24 hours. */
    static final Duration IDEMPOTENCY_TTL = Duration.ofHours(24);

    @Bean
    Clock clock() {
        return Clock.systemUTC();
    }

    @Bean
    DelinquencyPolicy delinquencyPolicy() {
        return DelinquencyPolicy.standard();
    }

    @Bean
    LoanRepository loanRepository() {
        return new InMemoryLoanRepository();
    }

    @Bean
    LoanEventPublisher loanEventPublisher() {
        return new LoggingEventPublisher();
    }

    @Bean
    ExchangeRates exchangeRates() {
        return new NoExchangeRates();
    }

    @Bean
    IdempotencyStore idempotencyStore(Clock clock) {
        return new InMemoryIdempotencyStore(clock, IDEMPOTENCY_TTL);
    }

    @Bean
    OriginateLoan originateLoan(LoanRepository repository, LoanEventPublisher publisher) {
        return new OriginateLoanService(repository, publisher);
    }

    @Bean
    GetLoan getLoan(LoanRepository repository) {
        return new GetLoanService(repository);
    }

    @Bean
    ActivateLoan activateLoan(LoanRepository repository, LoanEventPublisher publisher, Clock clock) {
        return new ActivateLoanService(repository, publisher, clock);
    }

    @Bean
    CloseLoan closeLoan(LoanRepository repository, LoanEventPublisher publisher, Clock clock) {
        return new CloseLoanService(repository, publisher, clock);
    }

    @Bean
    ApplyPayment applyPayment(LoanRepository repository, LoanEventPublisher publisher, ExchangeRates rates,
                              Clock clock) {
        return new ApplyPaymentService(repository, publisher, rates, clock);
    }

    @Bean
    EvaluateDelinquency evaluateDelinquency(LoanRepository repository, LoanEventPublisher publisher, Clock clock,
                                            DelinquencyPolicy policy) {
        return new EvaluateDelinquencyService(repository, publisher, clock, policy);
    }
}
