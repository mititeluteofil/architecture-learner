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
import dev.architecturelearner.loanservicing.loan.domain.service.DelinquencyPolicy;
import dev.architecturelearner.loanservicing.loan.adapter.messaging.Inbox;
import dev.architecturelearner.loanservicing.loan.adapter.messaging.Outbox;
import dev.architecturelearner.loanservicing.loan.adapter.messaging.ReplyOutbox;
import dev.architecturelearner.loanservicing.loan.adapter.persistence.JdbcInbox;
import dev.architecturelearner.loanservicing.loan.adapter.persistence.JdbcOutbox;
import dev.architecturelearner.loanservicing.loan.adapter.persistence.OutboxWriter;
import org.springframework.context.annotation.Bean;
import org.springframework.context.annotation.Configuration;
import org.springframework.scheduling.annotation.EnableScheduling;
import org.springframework.transaction.PlatformTransactionManager;
import org.springframework.transaction.TransactionDefinition;
import org.springframework.transaction.support.TransactionTemplate;

import java.time.Clock;
import java.time.Instant;
import java.util.List;
import java.util.Optional;
import java.util.UUID;

/**
 * Wires the use cases to the persistence adapter. Each command use case is one transaction (ADR-0011): the
 * repository save and the outbox insert commit or roll back together (ADR-0020). Reads run read-only at
 * REPEATABLE_READ, because loading a loan is two queries and must see one snapshot.
 * The repository, the outbox writer and the idempotency store are components of the persistence adapter.
 */
@Configuration(proxyBeanMethods = false)
@EnableScheduling
class LoanServiceConfiguration {

    @Bean
    Clock clock() {
        return Clock.systemUTC();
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

    /** The relay lives in the messaging adapter and the SQL in the persistence adapter; this joins them. */
    @Bean
    Outbox outbox(JdbcOutbox jdbc) {
        return new Outbox() {
            @Override
            public List<Message> lockBatch(int limit) {
                return jdbc.lockBatch(limit).stream()
                        .map(row -> new Message(row.id(), row.aggregateType(), row.aggregateId(), row.eventType(),
                                row.payload(), row.occurredAt(), row.topic()))
                        .toList();
            }

            @Override
            public void markPublished(UUID id) {
                jdbc.markPublished(id);
            }

            @Override
            public void recordFailure(UUID id) {
                jdbc.recordFailure(id);
            }

            @Override
            public int deletePublishedBefore(Instant cutoff) {
                return jdbc.deletePublishedBefore(cutoff);
            }
        };
    }

    /** The command listener lives in the messaging adapter; the inbox table in the persistence adapter. */
    @Bean
    Inbox inbox(JdbcInbox jdbc) {
        return jdbc::firstDelivery;
    }

    /** Replies reach {@code loan.replies.v1} through the outbox, like events (ADR-0024). */
    @Bean
    ReplyOutbox replyOutbox(OutboxWriter writer) {
        return writer::appendReply;
    }

    @Bean
    OriginateLoan originateLoan(LoanRepository repository, LoanEventPublisher publisher,
                                PlatformTransactionManager transactions) {
        OriginateLoan service = new OriginateLoanService(repository, publisher);
        TransactionTemplate tx = new TransactionTemplate(transactions);
        return command -> tx.execute(status -> service.handle(command));
    }

    @Bean
    GetLoan getLoan(LoanRepository repository, PlatformTransactionManager transactions) {
        GetLoan service = new GetLoanService(repository);
        TransactionTemplate tx = new TransactionTemplate(transactions);
        tx.setReadOnly(true);
        tx.setIsolationLevel(TransactionDefinition.ISOLATION_REPEATABLE_READ);
        return command -> tx.execute(status -> service.handle(command));
    }

    @Bean
    ActivateLoan activateLoan(LoanRepository repository, LoanEventPublisher publisher, Clock clock,
                              PlatformTransactionManager transactions) {
        ActivateLoan service = new ActivateLoanService(repository, publisher, clock);
        TransactionTemplate tx = new TransactionTemplate(transactions);
        return command -> tx.execute(status -> service.handle(command));
    }

    @Bean
    ApplyPayment applyPayment(LoanRepository repository, LoanEventPublisher publisher, ExchangeRates exchangeRates,
                              PlatformTransactionManager transactions) {
        ApplyPayment service = new ApplyPaymentService(repository, publisher, exchangeRates);
        TransactionTemplate tx = new TransactionTemplate(transactions);
        return command -> tx.execute(status -> service.handle(command));
    }

    @Bean
    CloseLoan closeLoan(LoanRepository repository, LoanEventPublisher publisher, Clock clock,
                        PlatformTransactionManager transactions) {
        CloseLoan service = new CloseLoanService(repository, publisher, clock);
        TransactionTemplate tx = new TransactionTemplate(transactions);
        return command -> tx.execute(status -> service.handle(command));
    }

    @Bean
    EvaluateDelinquency evaluateDelinquency(LoanRepository repository, LoanEventPublisher publisher, Clock clock,
                                            DelinquencyPolicy policy, PlatformTransactionManager transactions) {
        EvaluateDelinquency service = new EvaluateDelinquencyService(repository, publisher, clock, policy);
        TransactionTemplate tx = new TransactionTemplate(transactions);
        return command -> tx.execute(status -> service.handle(command));
    }
}
