package dev.architecturelearner.loanservicing.payments.adapter.persistence;

import org.springframework.context.annotation.Bean;
import org.springframework.context.annotation.Configuration;
import org.springframework.jdbc.core.simple.JdbcClient;
import org.springframework.transaction.support.TransactionTemplate;

import java.time.Clock;

@Configuration(proxyBeanMethods = false)
public class PersistenceConfiguration {

    @Bean
    JdbcPaymentRepository paymentRepository(JdbcClient jdbc) {
        return new JdbcPaymentRepository(jdbc);
    }

    @Bean
    JdbcSagaRepository sagaRepository(JdbcClient jdbc, Clock clock) {
        return new JdbcSagaRepository(jdbc, clock);
    }

    @Bean
    JdbcRefundRepository refundRepository(JdbcClient jdbc) {
        return new JdbcRefundRepository(jdbc);
    }

    @Bean
    JdbcLoanViewRepository loanViewRepository(JdbcClient jdbc) {
        return new JdbcLoanViewRepository(jdbc);
    }

    @Bean
    JdbcInbox jdbcInbox(JdbcClient jdbc, Clock clock) {
        return new JdbcInbox(jdbc, clock);
    }

    @Bean
    JdbcOutbox jdbcOutbox(JdbcClient jdbc, TransactionTemplate transaction) {
        return new JdbcOutbox(jdbc, transaction);
    }

    @Bean
    OutboxWriter outboxWriter(JdbcOutbox outbox, Clock clock, EnvelopeBuilder envelopes) {
        return new OutboxWriter(outbox, clock, envelopes);
    }
}
