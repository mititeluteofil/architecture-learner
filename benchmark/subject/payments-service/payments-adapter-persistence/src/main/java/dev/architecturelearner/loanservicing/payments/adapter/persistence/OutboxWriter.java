package dev.architecturelearner.loanservicing.payments.adapter.persistence;

import dev.architecturelearner.loanservicing.payments.application.port.out.SagaMessages;
import dev.architecturelearner.loanservicing.payments.domain.event.PaymentEvent;

import java.time.Clock;
import java.time.Instant;
import java.time.temporal.ChronoUnit;
import java.util.UUID;

/**
 * Writes the saga's messages into {@code outbox} inside the caller's transaction instead of sending them
 * (ADR-0020). The relay sorts by {@code occurred_at}, so rows written in one transaction are kept 1 microsecond
 * apart to keep their order.
 */
public final class OutboxWriter implements SagaMessages {

    private final JdbcOutbox outbox;
    private final Clock clock;
    private final EnvelopeBuilder envelopes;
    private Instant last = Instant.EPOCH;

    public OutboxWriter(JdbcOutbox outbox, Clock clock, EnvelopeBuilder envelopes) {
        this.outbox = outbox;
        this.clock = clock;
        this.envelopes = envelopes;
    }

    @Override
    public void sendApplyPayment(ApplyPaymentToLoan command) {
        Instant at = next();
        append(envelopes.applyPaymentToLoan(command, at), at);
    }

    @Override
    public void publish(PaymentEvent event) {
        Instant at = next();
        append(envelopes.event(event, UUID.randomUUID(), at), at);
    }

    private void append(EnvelopeBuilder.Built built, Instant at) {
        outbox.append(UUID.randomUUID(), built.topic(), built.key(), built.type(), built.envelopeJson(),
            built.headersJson(), at);
    }

    private synchronized Instant next() {
        Instant now = clock.instant().truncatedTo(ChronoUnit.MICROS);
        last = now.isAfter(last) ? now : last.plus(1, ChronoUnit.MICROS);
        return last;
    }
}
