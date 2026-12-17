package dev.architecturelearner.loanservicing.payments.adapter.messaging;

import org.apache.kafka.clients.producer.ProducerRecord;
import org.slf4j.Logger;
import org.slf4j.LoggerFactory;
import org.springframework.kafka.core.KafkaTemplate;
import org.springframework.scheduling.annotation.Scheduled;

import java.nio.charset.StandardCharsets;
import java.time.Duration;
import java.util.concurrent.TimeUnit;

/**
 * Polls the outbox and sends each message to its topic, waiting for the broker's ack before the row is marked
 * published (ADR-0020). Delivery is at-least-once. The row holds the finished envelope, topic and key.
 */
public class OutboxRelay {

    static final int BATCH_SIZE = 100;

    private static final Logger log = LoggerFactory.getLogger(OutboxRelay.class);

    private final OutboxSource source;
    private final KafkaTemplate<String, String> kafka;
    private final Duration sendTimeout;

    public OutboxRelay(OutboxSource source, KafkaTemplate<String, String> kafka, Duration sendTimeout) {
        this.source = source;
        this.kafka = kafka;
        this.sendTimeout = sendTimeout;
    }

    @Scheduled(fixedDelayString = "${payments.outbox.relay.interval-ms:500}")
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
        var record = new ProducerRecord<>(message.topic(), message.messageKey(), message.envelope());
        record.headers().add("ce_type", message.eventType().getBytes(StandardCharsets.UTF_8));
        kafka.send(record).get(sendTimeout.toMillis(), TimeUnit.MILLISECONDS);
    }
}
