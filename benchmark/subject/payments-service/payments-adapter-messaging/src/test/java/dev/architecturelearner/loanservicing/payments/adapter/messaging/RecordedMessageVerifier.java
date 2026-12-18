package dev.architecturelearner.loanservicing.payments.adapter.messaging;

import com.fasterxml.jackson.databind.ObjectMapper;
import org.apache.kafka.clients.producer.ProducerRecord;
import org.apache.kafka.common.header.Header;
import org.springframework.cloud.contract.verifier.converter.YamlContract;
import org.springframework.cloud.contract.verifier.messaging.MessageVerifierReceiver;
import org.springframework.cloud.contract.verifier.messaging.MessageVerifierSender;
import org.springframework.cloud.contract.verifier.messaging.internal.ContractVerifierMessage;
import org.springframework.cloud.contract.verifier.messaging.internal.ContractVerifierMessaging;

import java.nio.charset.StandardCharsets;
import java.util.LinkedHashMap;
import java.util.Map;
import java.util.concurrent.TimeUnit;

/**
 * Lets the generated producer tests read what the relay sent through {@link RecordingKafka}. Nothing is ever sent
 * the other way: producer tests only start from a trigger method in the base class.
 */
final class RecordedMessageVerifier implements MessageVerifierReceiver<ProducerRecord<String, String>>,
    MessageVerifierSender<ProducerRecord<String, String>> {

    private final RecordingKafka kafka;

    RecordedMessageVerifier(RecordingKafka kafka) {
        this.kafka = kafka;
    }

    static ContractVerifierMessaging<ProducerRecord<String, String>> messaging(RecordingKafka kafka,
                                                                              ObjectMapper mapper) {
        var verifier = new RecordedMessageVerifier(kafka);
        return new ContractVerifierMessaging<>(verifier, verifier) {
            @Override
            protected ContractVerifierMessage convert(ProducerRecord<String, String> record) {
                try {
                    Map<String, Object> headers = new LinkedHashMap<>();
                    for (Header header : record.headers()) {
                        headers.put(header.key(), new String(header.value(), StandardCharsets.UTF_8));
                    }
                    headers.put("kafka_messageKey", record.key());
                    return new ContractVerifierMessage(mapper.readValue(record.value(), Map.class), headers);
                } catch (Exception e) {
                    throw new IllegalStateException(e);
                }
            }
        };
    }

    @Override
    public ProducerRecord<String, String> receive(String destination, long timeout, TimeUnit timeUnit,
                                                  YamlContract contract) {
        return kafka.sent.stream().filter(record -> record.topic().equals(destination)).findFirst().orElse(null);
    }

    @Override
    public ProducerRecord<String, String> receive(String destination, YamlContract contract) {
        return receive(destination, 5, TimeUnit.SECONDS, contract);
    }

    @Override
    public void send(ProducerRecord<String, String> message, String destination, YamlContract contract) {
        throw new UnsupportedOperationException("producer contract tests never send");
    }

    @Override
    public <T> void send(T payload, Map<String, Object> headers, String destination, YamlContract contract) {
        throw new UnsupportedOperationException("producer contract tests never send");
    }
}
