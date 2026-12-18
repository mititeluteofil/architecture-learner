package dev.architecturelearner.loanservicing.payments.adapter.messaging;

import dev.architecturelearner.loanservicing.payments.application.port.out.OutboxStore;
import dev.architecturelearner.loanservicing.payments.application.port.out.OutboxStore.OutboxMessage;
import dev.architecturelearner.loanservicing.payments.application.port.out.OutboxStore.Outcomes;
import org.apache.kafka.common.errors.RetriableException;
import org.slf4j.Logger;
import org.slf4j.LoggerFactory;
import org.springframework.scheduling.annotation.Scheduled;

import java.util.HashSet;
import java.util.List;
import java.util.Set;
import java.util.UUID;
import java.util.function.Function;

/**
 * Polls the outbox and sends unpublished events to Kafka (ADR-0020). Delivery is at-least-once: if the process dies
 * after a send but before the batch commits, the rows are sent again with the same envelope {@code id}.
 */
public final class OutboxRelay {

    static final int BATCH_SIZE = 100;

    private static final Logger LOG = LoggerFactory.getLogger(OutboxRelay.class);

    private final OutboxStore store;
    private final EventSender sender;
    private final EventEnvelopeSerializer serializer;
    private final Function<OutboxMessage, String> router;

    /** Every message goes to one topic. */
    public OutboxRelay(OutboxStore store, EventSender sender, EventEnvelopeSerializer serializer, String topic) {
        this(store, sender, serializer, message -> topic);
    }

    /** The topic is chosen per message, for an outbox that carries events and replies (ADR-0021). */
    public OutboxRelay(OutboxStore store, EventSender sender, EventEnvelopeSerializer serializer,
                       Function<OutboxMessage, String> router) {
        this.store = store;
        this.sender = sender;
        this.serializer = serializer;
        this.router = router;
    }

    @Scheduled(fixedDelayString = "${payments.outbox.relay.interval:PT0.5S}")
    public void relay() {
        try {
            store.relayBatch(BATCH_SIZE, this::sendBatch);
        } catch (RuntimeException e) {
            LOG.warn("Outbox relay run failed; it will be retried", e);
        }
    }

    /**
     * A failed send counts an attempt and holds back the rest of that loan's events in this batch, so a loan's
     * events never arrive out of order. If the broker looks unavailable the whole batch stops.
     */
    void sendBatch(List<OutboxMessage> messages, Outcomes outcomes) {
        Set<UUID> blockedLoans = new HashSet<>();
        for (OutboxMessage message : messages) {
            if (blockedLoans.contains(message.aggregateId())) {
                continue;
            }
            try {
                sender.send(router.apply(message), message.aggregateId().toString(), serializer.serialize(message));
                outcomes.published(message.id());
            } catch (InterruptedException e) {
                Thread.currentThread().interrupt();
                return;
            } catch (Exception e) {
                outcomes.failed(message.id());
                blockedLoans.add(message.aggregateId());
                LOG.warn("Could not send outbox message {} ({}), attempt {}", message.id(), message.eventType(),
                        message.attempts() + 1, e);
                if (brokerUnavailable(e)) {
                    return;
                }
            }
        }
    }

    private static boolean brokerUnavailable(Throwable e) {
        for (Throwable t = e; t != null; t = t.getCause()) {
            if (t instanceof RetriableException || t instanceof java.util.concurrent.TimeoutException) {
                return true;
            }
        }
        return false;
    }
}
