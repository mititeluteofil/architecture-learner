package dev.architecturelearner.loanservicing.loan.bootstrap.bridge;

import com.fasterxml.jackson.databind.ObjectMapper;
import dev.architecturelearner.loanservicing.loan.adapter.messaging.CommandInbox;
import dev.architecturelearner.loanservicing.loan.adapter.messaging.EventEnvelopeSerializer;
import dev.architecturelearner.loanservicing.loan.adapter.messaging.OutboxSource;
import dev.architecturelearner.loanservicing.loan.adapter.messaging.ReplyOutbox;
import dev.architecturelearner.loanservicing.loan.adapter.persistence.JdbcIdempotencyStore;
import dev.architecturelearner.loanservicing.loan.adapter.persistence.JdbcInbox;
import dev.architecturelearner.loanservicing.loan.adapter.persistence.JdbcOutboxStore;
import dev.architecturelearner.loanservicing.loan.adapter.persistence.OutboxEventSerializer;
import dev.architecturelearner.loanservicing.loan.web.idempotency.IdempotencyStore;
import dev.architecturelearner.loanservicing.loan.web.idempotency.IdempotentExecutor;
import org.springframework.context.annotation.Bean;
import org.springframework.context.annotation.Configuration;
import org.springframework.transaction.support.TransactionTemplate;

import java.time.Clock;
import java.util.UUID;

/**
 * Adapters may not depend on each other (ADR-0012), so each declares the small interface it needs and this is
 * the only place that connects them.
 */
@Configuration(proxyBeanMethods = false)
public class BridgeConfiguration {

    @Bean
    OutboxEventSerializer outboxEventSerializer(EventEnvelopeSerializer envelopes) {
        return event -> new OutboxEventSerializer.Serialized(envelopes.eventType(event), envelopes.data(event),
            envelopes.headers(event));
    }

    @Bean
    OutboxSource outboxSource(JdbcOutboxStore store) {
        return new JdbcOutboxSource(store);
    }

    @Bean
    CommandInbox commandInbox(JdbcInbox inbox) {
        return inbox::firstDelivery;
    }

    /** Replies go through the same outbox as events, so they are as reliable (ADR-0020). */
    @Bean
    ReplyOutbox replyOutbox(JdbcOutboxStore store, Clock clock) {
        return (aggregateId, eventType, payloadJson, headersJson) -> store.append(UUID.randomUUID(), "Loan",
            aggregateId, eventType, payloadJson, headersJson, clock.instant());
    }

    @Bean
    IdempotencyStore idempotencyStore(JdbcIdempotencyStore store, ObjectMapper mapper) {
        return new TableIdempotencyStore(store, mapper);
    }

    @Bean
    IdempotentExecutor.TransactionWrapper idempotencyTransaction(TransactionTemplate tx) {
        return new IdempotentExecutor.TransactionWrapper() {
            @Override
            public <T> T inTransaction(java.util.function.Supplier<T> work) {
                return tx.execute(status -> work.get());
            }
        };
    }
}
