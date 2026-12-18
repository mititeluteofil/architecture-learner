package dev.architecturelearner.loanservicing.payments.bootstrap;

import dev.architecturelearner.loanservicing.payments.adapter.messaging.Outbox;
import dev.architecturelearner.loanservicing.payments.adapter.persistence.JdbcInbox;
import dev.architecturelearner.loanservicing.payments.adapter.persistence.JdbcOutbox;
import dev.architecturelearner.loanservicing.payments.application.port.in.GetPayment;
import dev.architecturelearner.loanservicing.payments.application.port.in.HandleLoanReply;
import dev.architecturelearner.loanservicing.payments.application.port.in.IssueRequestedRefunds;
import dev.architecturelearner.loanservicing.payments.application.port.in.ReceivePayment;
import dev.architecturelearner.loanservicing.payments.application.port.in.SweepTimedOutSagas;
import dev.architecturelearner.loanservicing.payments.application.port.in.TrackLoan;
import dev.architecturelearner.loanservicing.payments.application.port.out.Inbox;
import dev.architecturelearner.loanservicing.payments.application.port.out.LoanViews;
import dev.architecturelearner.loanservicing.payments.application.port.out.PaymentMessages;
import dev.architecturelearner.loanservicing.payments.application.port.out.PaymentRepository;
import dev.architecturelearner.loanservicing.payments.application.port.out.RefundGateway;
import dev.architecturelearner.loanservicing.payments.application.port.out.RefundRequests;
import dev.architecturelearner.loanservicing.payments.application.port.out.SagaAlerts;
import dev.architecturelearner.loanservicing.payments.application.port.out.SagaRepository;
import dev.architecturelearner.loanservicing.payments.application.service.GetPaymentService;
import dev.architecturelearner.loanservicing.payments.application.service.HandleLoanReplyService;
import dev.architecturelearner.loanservicing.payments.application.service.IssueRequestedRefundsService;
import dev.architecturelearner.loanservicing.payments.application.service.ReceivePaymentService;
import dev.architecturelearner.loanservicing.payments.application.service.SweepTimedOutSagasService;
import dev.architecturelearner.loanservicing.payments.application.service.TrackLoanService;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaPolicy;
import io.micrometer.core.instrument.MeterRegistry;
import org.springframework.beans.factory.annotation.Value;
import org.springframework.context.annotation.Bean;
import org.springframework.context.annotation.Configuration;
import org.springframework.scheduling.annotation.EnableScheduling;
import org.springframework.transaction.PlatformTransactionManager;
import org.springframework.transaction.TransactionDefinition;
import org.springframework.transaction.support.TransactionTemplate;

import java.time.Clock;
import java.time.Duration;
import java.time.Instant;
import java.util.List;
import java.util.UUID;

/**
 * Wires the use cases to the persistence adapter. Each use case is one transaction, so a saga change, its outbox rows,
 * its refund request and its inbox row commit or roll back together (ADR-0020, ADR-0024). Reads run read-only at
 * REPEATABLE_READ, because a payment and its saga are two queries and must come from one snapshot.
 */
@Configuration(proxyBeanMethods = false)
@EnableScheduling
class PaymentsServiceConfiguration {

    @Bean
    Clock clock() {
        return Clock.systemUTC();
    }

    /** ADR-0023: wait 5 minutes for a reply, resend at most 3 times. The system test shortens the timeout. */
    @Bean
    SagaPolicy sagaPolicy(@Value("${payments.saga.timeout:PT5M}") Duration timeout,
                          @Value("${payments.saga.max-resends:3}") int maxResends) {
        return new SagaPolicy(timeout, maxResends);
    }

    /** The fake of the spec: it only logs. */
    @Bean
    RefundGateway refundGateway() {
        return new LoggingRefundGateway();
    }

    @Bean
    SagaAlerts sagaAlerts(MeterRegistry registry) {
        return new MicrometerSagaAlerts(registry);
    }

    /** The messaging adapter may not see the persistence adapter; this joins the relay to the outbox SQL. */
    @Bean
    Outbox outbox(JdbcOutbox jdbc) {
        return new Outbox() {
            @Override
            public List<Message> lockBatch(int limit) {
                return jdbc.lockBatch(limit).stream()
                        .map(row -> new Message(row.id(), row.aggregateType(), row.aggregateId(), row.eventType(),
                                row.payload(), row.occurredAt(), row.topic(), row.key()))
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

    @Bean
    Inbox inbox(JdbcInbox jdbc) {
        return jdbc;
    }

    @Bean
    ReceivePayment receivePayment(PaymentRepository payments, SagaRepository sagas, PaymentMessages messages,
                                  RefundRequests refunds, SagaAlerts alerts, Clock clock, SagaPolicy policy,
                                  PlatformTransactionManager transactions) {
        ReceivePayment service = new ReceivePaymentService(payments, sagas, messages, refunds, alerts, clock, policy);
        TransactionTemplate tx = new TransactionTemplate(transactions);
        return command -> tx.execute(status -> service.handle(command));
    }

    @Bean
    GetPayment getPayment(PaymentRepository payments, SagaRepository sagas, PlatformTransactionManager transactions) {
        GetPayment service = new GetPaymentService(payments, sagas);
        TransactionTemplate tx = new TransactionTemplate(transactions);
        tx.setReadOnly(true);
        tx.setIsolationLevel(TransactionDefinition.ISOLATION_REPEATABLE_READ);
        return query -> tx.execute(status -> service.handle(query));
    }

    @Bean
    HandleLoanReply handleLoanReply(Inbox inbox, PaymentRepository payments, SagaRepository sagas,
                                    PaymentMessages messages, RefundRequests refunds, SagaAlerts alerts, Clock clock,
                                    SagaPolicy policy, PlatformTransactionManager transactions) {
        HandleLoanReply service = new HandleLoanReplyService(inbox, payments, sagas, messages, refunds, alerts, clock,
                policy);
        TransactionTemplate tx = new TransactionTemplate(transactions);
        return (messageId, reply) -> tx.executeWithoutResult(status -> service.handle(messageId, reply));
    }

    @Bean
    TrackLoan trackLoan(Inbox inbox, LoanViews views, PlatformTransactionManager transactions) {
        TrackLoan service = new TrackLoanService(inbox, views);
        TransactionTemplate tx = new TransactionTemplate(transactions);
        return (messageId, change) -> tx.executeWithoutResult(status -> service.handle(messageId, change));
    }

    @Bean
    SweepTimedOutSagas sweepTimedOutSagas(PaymentRepository payments, SagaRepository sagas, PaymentMessages messages,
                                          RefundRequests refunds, SagaAlerts alerts, Clock clock, SagaPolicy policy,
                                          PlatformTransactionManager transactions) {
        SweepTimedOutSagas service = new SweepTimedOutSagasService(payments, sagas, messages, refunds, alerts, clock,
                policy);
        TransactionTemplate tx = new TransactionTemplate(transactions);
        return () -> tx.execute(status -> service.sweep());
    }

    @Bean
    IssueRequestedRefunds issueRequestedRefunds(RefundRequests requests, RefundGateway gateway,
                                                PaymentRepository payments, SagaRepository sagas,
                                                PaymentMessages messages, SagaAlerts alerts, Clock clock,
                                                SagaPolicy policy, PlatformTransactionManager transactions) {
        IssueRequestedRefunds service = new IssueRequestedRefundsService(requests, gateway, payments, sagas, messages,
                alerts, clock, policy);
        TransactionTemplate tx = new TransactionTemplate(transactions);
        return () -> tx.execute(status -> service.issue());
    }
}
