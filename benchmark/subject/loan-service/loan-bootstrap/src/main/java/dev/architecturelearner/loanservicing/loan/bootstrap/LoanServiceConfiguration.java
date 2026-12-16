package dev.architecturelearner.loanservicing.loan.bootstrap;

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
import dev.architecturelearner.loanservicing.loan.application.testing.InMemoryIdempotencyStore;
import dev.architecturelearner.loanservicing.loan.application.testing.InMemoryLoanRepository;
import dev.architecturelearner.loanservicing.loan.domain.service.DelinquencyPolicy;
import org.springframework.context.annotation.Bean;
import org.springframework.context.annotation.Configuration;

import java.time.Clock;
import java.util.Optional;
import java.util.concurrent.locks.ReentrantLock;
import java.util.function.Supplier;

/**
 * Wires the use cases to in-memory adapters (P3's test-jar) until P5 brings persistence.
 * Those adapters are not thread-safe, so every use case runs under one shared lock; P5's transactions replace it.
 */
@Configuration(proxyBeanMethods = false)
class LoanServiceConfiguration {

    private final ReentrantLock lock = new ReentrantLock();

    @Bean
    Clock clock() {
        return Clock.systemUTC();
    }

    @Bean
    LoanRepository loanRepository() {
        return new InMemoryLoanRepository();
    }

    /** Nothing consumes events yet; P5 adds the outbox. */
    @Bean
    LoanEventPublisher loanEventPublisher() {
        return events -> {
        };
    }

    /** No rate source exists, so a currency mismatch stays a mismatch (422). */
    @Bean
    ExchangeRates exchangeRates() {
        return (from, to) -> Optional.empty();
    }

    @Bean
    DelinquencyPolicy delinquencyPolicy() {
        return DelinquencyPolicy.standard();
    }

    @Bean
    IdempotencyStore idempotencyStore(Clock clock) {
        return new InMemoryIdempotencyStore(clock);
    }

    @Bean
    OriginateLoan originateLoan(LoanRepository repository, LoanEventPublisher publisher) {
        OriginateLoan service = new OriginateLoanService(repository, publisher);
        return command -> locked(() -> service.handle(command));
    }

    @Bean
    GetLoan getLoan(LoanRepository repository) {
        GetLoan service = new GetLoanService(repository);
        return command -> locked(() -> service.handle(command));
    }

    @Bean
    ActivateLoan activateLoan(LoanRepository repository, LoanEventPublisher publisher, Clock clock) {
        ActivateLoan service = new ActivateLoanService(repository, publisher, clock);
        return command -> locked(() -> service.handle(command));
    }

    @Bean
    ApplyPayment applyPayment(LoanRepository repository, LoanEventPublisher publisher, ExchangeRates exchangeRates) {
        ApplyPayment service = new ApplyPaymentService(repository, publisher, exchangeRates);
        return command -> locked(() -> service.handle(command));
    }

    @Bean
    CloseLoan closeLoan(LoanRepository repository, LoanEventPublisher publisher, Clock clock) {
        CloseLoan service = new CloseLoanService(repository, publisher, clock);
        return command -> locked(() -> service.handle(command));
    }

    @Bean
    EvaluateDelinquency evaluateDelinquency(LoanRepository repository, LoanEventPublisher publisher, Clock clock,
                                            DelinquencyPolicy policy) {
        EvaluateDelinquency service = new EvaluateDelinquencyService(repository, publisher, clock, policy);
        return command -> locked(() -> service.handle(command));
    }

    private <T> T locked(Supplier<T> action) {
        lock.lock();
        try {
            return action.get();
        } finally {
            lock.unlock();
        }
    }
}
