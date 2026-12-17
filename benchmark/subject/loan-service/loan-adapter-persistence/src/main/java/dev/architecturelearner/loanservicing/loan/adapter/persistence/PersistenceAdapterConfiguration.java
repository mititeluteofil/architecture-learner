package dev.architecturelearner.loanservicing.loan.adapter.persistence;

import com.fasterxml.jackson.databind.ObjectMapper;
import dev.architecturelearner.loanservicing.loan.application.port.out.IdempotencyStore;
import dev.architecturelearner.loanservicing.loan.application.port.out.Inbox;
import dev.architecturelearner.loanservicing.loan.application.port.out.LoanReplyPublisher;
import dev.architecturelearner.loanservicing.loan.application.port.out.LoanEventPublisher;
import dev.architecturelearner.loanservicing.loan.application.port.out.LoanRepository;
import dev.architecturelearner.loanservicing.loan.application.port.out.OutboxStore;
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
    LoanRepository loanRepository(JdbcClient jdbc) {
        return new JdbcLoanRepository(jdbc);
    }

    @Bean
    LoanEventPublisher loanEventPublisher(JdbcClient jdbc, ObjectMapper mapper, Clock clock) {
        return new OutboxWriter(jdbc, mapper, clock);
    }

    @Bean
    OutboxStore outboxStore(JdbcClient jdbc, TransactionTemplate transaction) {
        return new JdbcOutboxStore(jdbc, transaction);
    }

    @Bean
    IdempotencyStore idempotencyStore(JdbcClient jdbc, TransactionTemplate transaction, ObjectMapper mapper,
                                      Clock clock,
                                      @Value("${loan.idempotency.ttl:PT24H}") Duration ttl) {
        return new JdbcIdempotencyStore(jdbc, transaction, mapper, clock, ttl);
    }

    @Bean
    Inbox inbox(JdbcClient jdbc, Clock clock) {
        return new JdbcInbox(jdbc, clock);
    }

    @Bean
    LoanReplyPublisher loanReplyPublisher(JdbcClient jdbc, ObjectMapper mapper, Clock clock) {
        return new ReplyOutboxWriter(jdbc, mapper, clock);
    }
}
