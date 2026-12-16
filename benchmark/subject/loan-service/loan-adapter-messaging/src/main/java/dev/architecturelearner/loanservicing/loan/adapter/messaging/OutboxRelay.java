package dev.architecturelearner.loanservicing.loan.adapter.messaging;

import org.apache.kafka.common.errors.RetriableException;
import org.slf4j.Logger;
import org.slf4j.LoggerFactory;
import org.springframework.kafka.core.KafkaTemplate;
import org.springframework.scheduling.annotation.Scheduled;
import org.springframework.stereotype.Component;
import org.springframework.transaction.support.TransactionOperations;

import java.util.HashSet;
import java.util.List;
import java.util.Set;
import java.util.UUID;
import java.util.concurrent.TimeUnit;
import java.util.concurrent.TimeoutException;

/**
 * Moves outbox rows to Kafka (ADR-0020). One batch is one transaction: lock up to 100 unpublished rows, send each
 * with the ack awaited, mark it published, commit. Delivery is at-least-once: if the process dies after a send
 * and before the commit, the row is sent again, with the same envelope id.
 * <p>
 * Order per loan: when a send fails, the rest of that loan's rows in the batch wait for the next poll. A
 * retriable broker error ends the batch, so an outage does not keep the transaction and its locks open.
 */
@Component
public class OutboxRelay {

    static final int BATCH_SIZE = 100;
    static final long SEND_TIMEOUT_SECONDS = 30;

    private static final Logger LOG = LoggerFactory.getLogger(OutboxRelay.class);

    private final Outbox outbox;
    private final KafkaTemplate<String, String> kafka;
    private final EventEnvelopeSerializer serializer;
    private final TransactionOperations transaction;

    public OutboxRelay(Outbox outbox, KafkaTemplate<String, String> kafka, EventEnvelopeSerializer serializer,
                       TransactionOperations transaction) {
        this.outbox = outbox;
        this.kafka = kafka;
        this.serializer = serializer;
        this.transaction = transaction;
    }

    /** ISO-8601 durations: {@code @Scheduled} does not read {@code 500ms}. */
    @Scheduled(fixedDelayString = "${loan.outbox.relay.interval:PT0.5S}",
            initialDelayString = "${loan.outbox.relay.initial-delay:PT0.5S}")
    void scheduledPoll() {
        try {
            poll();
        } catch (RuntimeException e) {
            // Database or broker trouble; the rows are still unpublished, so the next poll retries.
            LOG.warn("Outbox relay poll failed: {}", e.toString());
        }
    }

    /** Relays one batch and returns how many messages were published. */
    public int poll() {
        Integer published = transaction.execute(status -> relayBatch());
        return published == null ? 0 : published;
    }

    private int relayBatch() {
        List<Outbox.Message> batch = outbox.lockBatch(BATCH_SIZE);
        Set<UUID> held = new HashSet<>();
        int published = 0;
        for (Outbox.Message message : batch) {
            if (held.contains(message.aggregateId())) {
                continue;
            }
            try {
                send(message);
            } catch (InterruptedException e) {
                Thread.currentThread().interrupt();
                break;
            } catch (Exception e) {
                outbox.recordFailure(message.id());
                LOG.warn("Could not send outbox message {} ({}): {}", message.id(), message.eventType(), e.toString());
                if (isRetriable(e)) {
                    break;
                }
                held.add(message.aggregateId());
                continue;
            }
            // Not inside the try: a database failure here must roll the batch back, not be counted as a send failure.
            outbox.markPublished(message.id());
            published++;
        }
        return published;
    }

    private void send(Outbox.Message message) throws Exception {
        String envelope = serializer.serialize(message);
        kafka.send(KafkaTopics.LOAN_EVENTS, message.aggregateId().toString(), envelope)
                .get(SEND_TIMEOUT_SECONDS, TimeUnit.SECONDS);
    }

    private static boolean isRetriable(Throwable error) {
        for (Throwable t = error; t != null; t = t.getCause() == t ? null : t.getCause()) {
            if (t instanceof RetriableException || t instanceof TimeoutException) {
                return true;
            }
        }
        return false;
    }
}
