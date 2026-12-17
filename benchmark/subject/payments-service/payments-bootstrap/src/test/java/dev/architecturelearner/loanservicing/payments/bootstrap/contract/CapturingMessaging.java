package dev.architecturelearner.loanservicing.payments.bootstrap.contract;

import dev.architecturelearner.loanservicing.payments.adapter.messaging.EventSender;
import org.springframework.cloud.contract.verifier.converter.YamlContract;
import org.springframework.cloud.contract.verifier.messaging.MessageVerifierReceiver;
import org.springframework.cloud.contract.verifier.messaging.MessageVerifierSender;
import org.springframework.cloud.contract.verifier.messaging.internal.ContractVerifierMessage;

import java.util.Map;
import java.util.concurrent.BlockingQueue;
import java.util.concurrent.ConcurrentHashMap;
import java.util.concurrent.LinkedBlockingQueue;
import java.util.concurrent.TimeUnit;

/**
 * Spring Cloud Contract 4.1 has no Kafka support, so the tests supply their own sender and receiver (ADR-0025).
 * This one stands in for the broker: it is the relay's {@link EventSender}, so everything the outbox relay would
 * put on a topic lands in a queue per topic, and {@code receive} reads from that queue. Everything before the
 * relay is real: the use case, the database, the outbox row and the envelope serializer. {@code send} puts a
 * message on the same queue, for contracts where the service is the consumer.
 */
public final class CapturingMessaging implements EventSender, MessageVerifierSender<ContractVerifierMessage>,
        MessageVerifierReceiver<ContractVerifierMessage> {

    private static final long DEFAULT_TIMEOUT_SECONDS = 20;

    private final Map<String, BlockingQueue<ContractVerifierMessage>> topics = new ConcurrentHashMap<>();

    /** Forget what earlier tests left behind. */
    public void clear() {
        topics.clear();
    }

    private BlockingQueue<ContractVerifierMessage> queue(String topic) {
        return topics.computeIfAbsent(topic, t -> new LinkedBlockingQueue<>());
    }

    // ---- the relay's side: the broker ----

    @Override
    public void send(String topic, String key, String value) {
        queue(topic).add(new ContractVerifierMessage(value, Map.of("kafka_receivedMessageKey", key)));
    }

    // ---- the verifier's side ----

    @Override
    public void send(ContractVerifierMessage message, String destination, YamlContract contract) {
        queue(destination).add(message);
    }

    @Override
    public <T> void send(T payload, Map<String, Object> headers, String destination, YamlContract contract) {
        queue(destination).add(new ContractVerifierMessage(payload, headers));
    }

    @Override
    public ContractVerifierMessage receive(String destination, long timeout, TimeUnit timeUnit, YamlContract contract) {
        try {
            return queue(destination).poll(timeout, timeUnit);
        } catch (InterruptedException e) {
            Thread.currentThread().interrupt();
            return null;
        }
    }

    @Override
    public ContractVerifierMessage receive(String destination, YamlContract contract) {
        return receive(destination, DEFAULT_TIMEOUT_SECONDS, TimeUnit.SECONDS, contract);
    }
}
