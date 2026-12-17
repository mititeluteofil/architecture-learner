package dev.architecturelearner.loanservicing.payments.bootstrap.bridge;

import dev.architecturelearner.loanservicing.payments.adapter.messaging.OutboxMessage;
import dev.architecturelearner.loanservicing.payments.adapter.messaging.OutboxSource;
import dev.architecturelearner.loanservicing.payments.adapter.messaging.PaymentsEnvelopes;
import dev.architecturelearner.loanservicing.payments.adapter.messaging.PaymentsInbox;
import dev.architecturelearner.loanservicing.payments.adapter.persistence.EnvelopeBuilder;
import dev.architecturelearner.loanservicing.payments.adapter.persistence.JdbcInbox;
import dev.architecturelearner.loanservicing.payments.adapter.persistence.JdbcOutbox;
import dev.architecturelearner.loanservicing.payments.application.port.out.SagaMessages;
import dev.architecturelearner.loanservicing.payments.domain.event.PaymentEvent;
import org.springframework.context.annotation.Bean;
import org.springframework.context.annotation.Configuration;

import java.time.Instant;
import java.util.UUID;

/**
 * Adapters may not depend on each other (ADR-0012), so each declares the small interface it needs and this is
 * the only place that connects them.
 */
@Configuration(proxyBeanMethods = false)
public class BridgeConfiguration {

    @Bean
    EnvelopeBuilder envelopeBuilder(PaymentsEnvelopes envelopes) {
        return new EnvelopeBuilder() {
            @Override
            public Built applyPaymentToLoan(SagaMessages.ApplyPaymentToLoan command, Instant now) {
                return built(envelopes.applyPaymentToLoan(command, now));
            }

            @Override
            public Built event(PaymentEvent event, UUID messageId, Instant now) {
                return built(envelopes.event(event, messageId, now));
            }
        };
    }

    private static EnvelopeBuilder.Built built(PaymentsEnvelopes.Outgoing outgoing) {
        return new EnvelopeBuilder.Built(outgoing.topic(), outgoing.key(), outgoing.type(), outgoing.envelopeJson(),
            outgoing.headersJson());
    }

    @Bean
    OutboxSource outboxSource(JdbcOutbox outbox) {
        return (limit, handler) -> outbox.relayBatch(limit, row -> handler.handle(new OutboxMessage(row.id(),
            row.topic(), row.messageKey(), row.eventType(), row.envelope(), row.headers(), row.occurredAt(),
            row.attempts())));
    }

    @Bean
    PaymentsInbox paymentsInbox(JdbcInbox inbox) {
        return inbox::firstDelivery;
    }
}
