package dev.architecturelearner.loanservicing.loan.adapter.persistence;

import org.springframework.context.annotation.Bean;
import org.springframework.context.annotation.Configuration;
import org.springframework.jdbc.core.simple.JdbcClient;
import org.springframework.transaction.support.TransactionTemplate;

import java.time.Clock;

@Configuration(proxyBeanMethods = false)
public class PersistenceConfiguration {

    @Bean
    JdbcLoanRepository loanRepository(JdbcClient jdbc, Clock clock) {
        return new JdbcLoanRepository(jdbc, clock);
    }

    @Bean
    OutboxWriter outboxWriter(JdbcClient jdbc, Clock clock, OutboxEventSerializer serializer) {
        return new OutboxWriter(jdbc, clock, serializer);
    }

    @Bean
    JdbcOutboxStore outboxStore(JdbcClient jdbc, TransactionTemplate transaction) {
        return new JdbcOutboxStore(jdbc, transaction);
    }

    @Bean
    JdbcInbox jdbcInbox(JdbcClient jdbc, Clock clock) {
        return new JdbcInbox(jdbc, clock);
    }

    @Bean
    JdbcIdempotencyStore jdbcIdempotencyStore(JdbcClient jdbc, Clock clock) {
        return new JdbcIdempotencyStore(jdbc, clock);
    }
}
