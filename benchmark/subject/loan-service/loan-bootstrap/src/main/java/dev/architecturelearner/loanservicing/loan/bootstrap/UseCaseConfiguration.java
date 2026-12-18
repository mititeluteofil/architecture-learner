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
import dev.architecturelearner.loanservicing.loan.bootstrap.adapter.RejectingExchangeRates;
import dev.architecturelearner.loanservicing.loan.domain.service.DelinquencyPolicy;
import org.springframework.context.annotation.Bean;
import org.springframework.context.annotation.Configuration;
import org.springframework.transaction.support.TransactionTemplate;

import java.time.Clock;

/**
 * Wires the use-case services. Each command runs in one transaction owned here, not in the domain or the services
 * (ADR-0011): the repository save and the outbox insert commit together or not at all (ADR-0020).
 */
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
    ExchangeRates exchangeRates() {
        return new RejectingExchangeRates();
    }

    @Bean
    OriginateLoan originateLoan(LoanRepository loans, LoanEventPublisher publisher, TransactionTemplate tx) {
        OriginateLoan service = new OriginateLoanService(loans, publisher);
        return command -> tx.execute(status -> service.originate(command));
    }

    @Bean
    GetLoan getLoan(LoanRepository loans) {
        return new GetLoanService(loans);
    }

    @Bean
    ActivateLoan activateLoan(LoanRepository loans, LoanEventPublisher publisher, Clock clock,
                              TransactionTemplate tx) {
        ActivateLoan service = new ActivateLoanService(loans, publisher, clock);
        return command -> tx.executeWithoutResult(status -> service.activate(command));
    }

    @Bean
    ApplyPayment applyPayment(LoanRepository loans, LoanEventPublisher publisher, ExchangeRates rates,
                              Clock clock, TransactionTemplate tx) {
        ApplyPayment service = new ApplyPaymentService(loans, publisher, rates, clock);
        return command -> tx.execute(status -> service.apply(command));
    }

    @Bean
    CloseLoan closeLoan(LoanRepository loans, LoanEventPublisher publisher, Clock clock, TransactionTemplate tx) {
        CloseLoan service = new CloseLoanService(loans, publisher, clock);
        return command -> tx.executeWithoutResult(status -> service.close(command));
    }

    @Bean
    EvaluateDelinquency evaluateDelinquency(LoanRepository loans, LoanEventPublisher publisher, Clock clock,
                                            DelinquencyPolicy policy, TransactionTemplate tx) {
        EvaluateDelinquency service = new EvaluateDelinquencyService(loans, publisher, clock, policy);
        return command -> tx.executeWithoutResult(status -> service.evaluate(command));
    }
}
