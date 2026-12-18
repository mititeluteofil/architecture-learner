package dev.architecturelearner.loanservicing.payments.adapter.messaging;

import org.springframework.kafka.core.KafkaTemplate;

import java.util.concurrent.TimeUnit;

/** Waits for the ack ({@code acks=all} comes from the producer settings, ADR-0020). */
public final class KafkaEventSender implements EventSender {

    private static final long ACK_TIMEOUT_SECONDS = 15;

    private final KafkaTemplate<String, String> kafka;

    public KafkaEventSender(KafkaTemplate<String, String> kafka) {
        this.kafka = kafka;
    }

    @Override
    public void send(String topic, String key, String value) throws Exception {
        kafka.send(topic, key, value).get(ACK_TIMEOUT_SECONDS, TimeUnit.SECONDS);
    }
}
