package dev.architecturelearner.loanservicing.loan.adapter.messaging;

import org.apache.kafka.clients.producer.ProducerRecord;
import org.slf4j.Logger;
import org.slf4j.LoggerFactory;
import org.springframework.kafka.core.KafkaTemplate;
import org.springframework.scheduling.annotation.Scheduled;

import java.nio.charset.StandardCharsets;
import java.time.Duration;
import java.util.concurrent.TimeUnit;

/**
 * Polls the outbox and sends each message to Kafka (events to {@code loan.events.v1}, the two payment replies to
 * {@code loan.replies.v1}), waiting for the broker's ack before the row is marked
 * published (ADR-0020). Delivery is at-least-once: a crash between the ack and the mark sends the row again.
 * Scheduling only happens where {@code @EnableScheduling} is on (loan-bootstrap switches it with
 * {@code loan.outbox.relay.enabled}); {@link #poll()} can also be called directly.
 */
public class OutboxRelay {

    static final int BATCH_SIZE = 100;

    private static final Logger log = LoggerFactory.getLogger(OutboxRelay.class);

    private final OutboxSource source;
    private final EventEnvelopeSerializer envelopes;
    private final KafkaTemplate<String, String> kafka;
    private final Duration sendTimeout;

    public OutboxRelay(OutboxSource source, EventEnvelopeSerializer envelopes, KafkaTemplate<String, String> kafka,
                       Duration sendTimeout) {
        this.source = source;
        this.envelopes = envelopes;
        this.kafka = kafka;
        this.sendTimeout = sendTimeout;
    }

    @Scheduled(fixedDelayString = "${loan.outbox.relay.interval-ms:500}")
    public void poll() {
        try {
            int published = source.relayBatch(BATCH_SIZE, this::send);
            if (published > 0) {
                log.debug("Relayed {} outbox message(s)", published);
            }
        } catch (RuntimeException e) {
            log.warn("Outbox relay batch failed, it will be retried: {}", e.toString());
        }
    }

    private void send(OutboxMessage message) throws Exception {
        String value = envelopes.envelope(message.id(), message.eventType(), message.aggregateId(),
            message.occurredAt(), message.payload());
        var record = new ProducerRecord<>(KafkaTopics.topicFor(message.eventType()), message.aggregateId().toString(), value);
        record.headers().add("ce_id", message.id().toString().getBytes(StandardCharsets.UTF_8));
        record.headers().add("ce_type", message.eventType().getBytes(StandardCharsets.UTF_8));
        kafka.send(record).get(sendTimeout.toMillis(), TimeUnit.MILLISECONDS);
    }
}
