package dev.architecturelearner.loanservicing.payments.adapter.persistence;

import dev.architecturelearner.loanservicing.payments.application.port.out.SagaMessages;
import dev.architecturelearner.loanservicing.payments.domain.event.PaymentEvent;

import java.time.Instant;
import java.util.UUID;

/**
 * What {@link OutboxWriter} needs to turn a message into an outbox row. Adapters may not depend on each other, so
 * the messaging adapter's serializer is plugged in by payments-bootstrap.
 */
public interface EnvelopeBuilder {

    /** The command's envelope id is its command id, so a resend is the same message to loan-service. */
    Built applyPaymentToLoan(SagaMessages.ApplyPaymentToLoan command, Instant now);

    Built event(PaymentEvent event, UUID messageId, Instant now);

    /** A complete envelope plus where it goes. */
    record Built(String topic, String key, String type, String envelopeJson, String headersJson) {}
}
