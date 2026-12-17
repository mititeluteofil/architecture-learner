package dev.architecturelearner.loanservicing.payments.adapter.persistence;

import com.fasterxml.jackson.databind.ObjectMapper;
import dev.architecturelearner.loanservicing.payments.application.port.out.IdempotencyStore;
import dev.architecturelearner.loanservicing.payments.application.port.out.Inbox;
import dev.architecturelearner.loanservicing.payments.application.port.out.LoanViews;
import dev.architecturelearner.loanservicing.payments.application.port.out.OutboxStore;
import dev.architecturelearner.loanservicing.payments.application.port.out.PaymentMessagePublisher;
import dev.architecturelearner.loanservicing.payments.application.port.out.PaymentRepository;
import dev.architecturelearner.loanservicing.payments.application.port.out.RefundRepository;
import dev.architecturelearner.loanservicing.payments.application.port.out.SagaRepository;
import org.springframework.beans.factory.annotation.Value;
import org.springframework.context.annotation.Bean;
import org.springframework.context.annotation.Configuration;
import org.springframework.jdbc.core.simple.JdbcClient;
import org.springframework.transaction.support.TransactionTemplate;

import java.time.Clock;
import java.time.Duration;

/** Entry point for the host application: {@code @Import} this to get the JDBC adapters. */
@Configuration(proxyBeanMethods = false)
public class PersistenceAdapterConfiguration {

    @Bean
    PaymentRepository paymentRepository(JdbcClient jdbc, Clock clock) {
        return new JdbcPaymentRepository(jdbc, clock);
    }

    @Bean
    SagaRepository sagaRepository(JdbcClient jdbc) {
        return new JdbcSagaRepository(jdbc);
    }

    @Bean
    RefundRepository refundRepository(JdbcClient jdbc, Clock clock) {
        return new JdbcRefundRepository(jdbc, clock);
    }

    @Bean
    LoanViews loanViews(JdbcClient jdbc, Clock clock) {
        return new JdbcLoanViews(jdbc, clock);
    }

    @Bean
    PaymentMessagePublisher paymentMessagePublisher(JdbcClient jdbc, ObjectMapper mapper, Clock clock) {
        return new OutboxWriter(jdbc, mapper, clock);
    }

    @Bean
    OutboxStore outboxStore(JdbcClient jdbc, TransactionTemplate transaction) {
        return new JdbcOutboxStore(jdbc, transaction);
    }

    @Bean
    Inbox inbox(JdbcClient jdbc, Clock clock) {
        return new JdbcInbox(jdbc, clock);
    }

    @Bean
    IdempotencyStore idempotencyStore(JdbcClient jdbc, TransactionTemplate transaction, ObjectMapper mapper,
                                      Clock clock, @Value("${payments.idempotency.ttl:PT24H}") Duration ttl) {
        return new JdbcIdempotencyStore(jdbc, transaction, mapper, clock, ttl);
    }
}
