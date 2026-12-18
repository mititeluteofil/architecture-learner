package dev.architecturelearner.loanservicing.loan.bootstrap;

import dev.architecturelearner.loanservicing.loan.adapter.messaging.MessagingAdapterConfiguration;
import dev.architecturelearner.loanservicing.loan.adapter.persistence.PersistenceAdapterConfiguration;
import dev.architecturelearner.loanservicing.loan.adapter.web.WebAdapterConfiguration;
import dev.architecturelearner.loanservicing.loan.application.port.in.ActivateLoan;
import dev.architecturelearner.loanservicing.loan.application.port.in.ApplyPayment;
import dev.architecturelearner.loanservicing.loan.application.port.in.CloseLoan;
import dev.architecturelearner.loanservicing.loan.application.port.in.EvaluateDelinquency;
import dev.architecturelearner.loanservicing.loan.application.port.in.GetLoan;
import dev.architecturelearner.loanservicing.loan.application.port.in.HandleApplyPaymentCommand;
import dev.architecturelearner.loanservicing.loan.application.port.in.OriginateLoan;
import dev.architecturelearner.loanservicing.loan.application.port.out.ExchangeRates;
import dev.architecturelearner.loanservicing.loan.application.port.out.Inbox;
import dev.architecturelearner.loanservicing.loan.application.port.out.LoanEventPublisher;
import dev.architecturelearner.loanservicing.loan.application.port.out.LoanReplyPublisher;
import dev.architecturelearner.loanservicing.loan.application.port.out.LoanRepository;
import dev.architecturelearner.loanservicing.loan.application.service.ActivateLoanService;
import dev.architecturelearner.loanservicing.loan.application.service.ApplyPaymentService;
import dev.architecturelearner.loanservicing.loan.application.service.CloseLoanService;
import dev.architecturelearner.loanservicing.loan.application.service.EvaluateDelinquencyService;
import dev.architecturelearner.loanservicing.loan.application.service.GetLoanService;
import dev.architecturelearner.loanservicing.loan.application.service.HandleApplyPaymentCommandService;
import dev.architecturelearner.loanservicing.loan.application.service.OriginateLoanService;
import dev.architecturelearner.loanservicing.loan.bootstrap.memory.NoExchangeRates;
import dev.architecturelearner.loanservicing.loan.domain.service.DelinquencyPolicy;
import org.springframework.context.annotation.Bean;
import org.springframework.context.annotation.Configuration;
import org.springframework.context.annotation.Import;

import java.time.Clock;

/**
 * Wires the framework-free use-case services to the adapters. Each use case runs inside {@link TransactionBoundary},
 * so saving the loan and writing its events to the outbox are one transaction (ADR-0020).
 */
@Configuration(proxyBeanMethods = false)
@Import({WebAdapterConfiguration.class, PersistenceAdapterConfiguration.class, MessagingAdapterConfiguration.class})
public class UseCaseConfiguration {

    @Bean
    Clock clock() {
        return Clock.systemUTC();
    }

    @Bean
    DelinquencyPolicy delinquencyPolicy() {
        return DelinquencyPolicy.standard();
    }

    @Bean
    ExchangeRates exchangeRates() {
        return new NoExchangeRates();
    }

    @Bean
    OriginateLoan originateLoan(LoanRepository repository, LoanEventPublisher publisher, TransactionBoundary tx) {
        OriginateLoan service = new OriginateLoanService(repository, publisher);
        return command -> tx.required(() -> service.execute(command));
    }

    @Bean
    GetLoan getLoan(LoanRepository repository, TransactionBoundary tx) {
        GetLoan service = new GetLoanService(repository);
        return command -> tx.required(() -> service.execute(command));
    }

    @Bean
    ActivateLoan activateLoan(LoanRepository repository, LoanEventPublisher publisher, Clock clock,
                              TransactionBoundary tx) {
        ActivateLoan service = new ActivateLoanService(repository, publisher, clock);
        return command -> tx.required(() -> service.execute(command));
    }

    @Bean
    CloseLoan closeLoan(LoanRepository repository, LoanEventPublisher publisher, Clock clock,
                        TransactionBoundary tx) {
        CloseLoan service = new CloseLoanService(repository, publisher, clock);
        return command -> tx.required(() -> service.execute(command));
    }

    @Bean
    ApplyPayment applyPayment(LoanRepository repository, LoanEventPublisher publisher, ExchangeRates rates,
                              Clock clock, TransactionBoundary tx) {
        ApplyPayment service = new ApplyPaymentService(repository, publisher, rates, clock);
        return command -> tx.required(() -> service.execute(command));
    }

    /**
     * The command handler wraps the <em>plain</em> {@link ApplyPaymentService}, not the transactional
     * {@link ApplyPayment} bean: the whole handler is one transaction, so a refused payment's rejection reply and
     * its inbox row commit together instead of being rolled back by the refusal.
     */
    @Bean
    HandleApplyPaymentCommand handleApplyPaymentCommand(LoanRepository repository, LoanEventPublisher publisher,
                                                        ExchangeRates rates, Clock clock, Inbox inbox,
                                                        LoanReplyPublisher replies, TransactionBoundary tx) {
        ApplyPayment plain = new ApplyPaymentService(repository, publisher, rates, clock);
        HandleApplyPaymentCommand service = new HandleApplyPaymentCommandService(inbox, plain, replies);
        return command -> tx.required(() -> {
            service.handle(command);
            return null;
        });
    }

    @Bean
    EvaluateDelinquency evaluateDelinquency(LoanRepository repository, LoanEventPublisher publisher, Clock clock,
                                            DelinquencyPolicy policy, TransactionBoundary tx) {
        EvaluateDelinquency service = new EvaluateDelinquencyService(repository, publisher, clock, policy);
        return command -> tx.required(() -> service.execute(command));
    }
}
