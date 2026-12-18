package dev.architecturelearner.loanservicing.payments.adapter.messaging;

import com.fasterxml.jackson.databind.ObjectMapper;
import dev.architecturelearner.loanservicing.payments.application.port.in.HandleLoanReply;
import dev.architecturelearner.loanservicing.payments.application.port.out.SagaMessages;
import dev.architecturelearner.loanservicing.payments.domain.model.CommandId;
import dev.architecturelearner.loanservicing.payments.domain.model.LoanId;
import dev.architecturelearner.loanservicing.payments.domain.model.Money;
import dev.architecturelearner.loanservicing.payments.domain.model.PaymentId;
import dev.architecturelearner.loanservicing.payments.domain.model.SagaId;
import org.apache.kafka.clients.admin.AdminClient;
import org.apache.kafka.clients.consumer.ConsumerConfig;
import org.apache.kafka.clients.consumer.ConsumerRecord;
import org.apache.kafka.clients.consumer.KafkaConsumer;
import org.apache.kafka.clients.producer.ProducerConfig;
import org.apache.kafka.common.serialization.StringDeserializer;
import org.apache.kafka.common.serialization.StringSerializer;
import org.junit.jupiter.api.Test;
import org.springframework.kafka.core.DefaultKafkaConsumerFactory;
import org.springframework.kafka.core.DefaultKafkaProducerFactory;
import org.springframework.kafka.core.KafkaTemplate;
import org.springframework.kafka.listener.ConcurrentMessageListenerContainer;
import org.springframework.kafka.listener.ContainerProperties;
import org.springframework.kafka.listener.MessageListener;
import org.springframework.transaction.support.TransactionOperations;
import org.testcontainers.kafka.KafkaContainer;

import java.math.BigDecimal;
import java.time.Duration;
import java.time.Instant;
import java.time.LocalDate;
import java.util.ArrayList;
import java.util.Currency;
import java.util.HashSet;
import java.util.List;
import java.util.Map;
import java.util.Set;
import java.util.UUID;
import java.util.concurrent.CopyOnWriteArrayList;

import static org.assertj.core.api.Assertions.assertThat;

/** Real Kafka: the relay's records arrive keyed by loan id, and a poison reply lands on the dead-letter topic. */
class KafkaRoundTripTest {

    static final KafkaContainer KAFKA = new KafkaContainer("apache/kafka:3.8.0");
    static final ObjectMapper MAPPER = new ObjectMapper();

    static {
        KAFKA.start();
        try (AdminClient admin = AdminClient.create(Map.of("bootstrap.servers", KAFKA.getBootstrapServers()))) {
            admin.createTopics(KafkaTopics.all()).all().get();
        } catch (Exception e) {
            throw new IllegalStateException(e);
        }
    }

    private static KafkaTemplate<String, String> template() {
        return new KafkaTemplate<>(new DefaultKafkaProducerFactory<>(Map.of(
            ProducerConfig.BOOTSTRAP_SERVERS_CONFIG, KAFKA.getBootstrapServers(),
            ProducerConfig.ACKS_CONFIG, "all",
            ProducerConfig.KEY_SERIALIZER_CLASS_CONFIG, StringSerializer.class,
            ProducerConfig.VALUE_SERIALIZER_CLASS_CONFIG, StringSerializer.class)));
    }

    private static Map<String, Object> consumerProps(String group) {
        return Map.of(ConsumerConfig.BOOTSTRAP_SERVERS_CONFIG, KAFKA.getBootstrapServers(),
            ConsumerConfig.GROUP_ID_CONFIG, group, ConsumerConfig.AUTO_OFFSET_RESET_CONFIG, "earliest",
            ConsumerConfig.KEY_DESERIALIZER_CLASS_CONFIG, StringDeserializer.class,
            ConsumerConfig.VALUE_DESERIALIZER_CLASS_CONFIG, StringDeserializer.class);
    }

    private static List<ConsumerRecord<String, String>> read(String topic, String key, int expected) {
        List<ConsumerRecord<String, String>> found = new ArrayList<>();
        try (KafkaConsumer<String, String> consumer = new KafkaConsumer<>(consumerProps("read-" + UUID.randomUUID()))) {
            consumer.subscribe(List.of(topic));
            long deadline = System.nanoTime() + Duration.ofSeconds(30).toNanos();
            while (found.size() < expected && System.nanoTime() < deadline) {
                consumer.poll(Duration.ofMillis(500)).forEach(r -> {
                    if (key.equals(r.key())) {
                        found.add(r);
                    }
                });
            }
        }
        return found;
    }

    @Test
    void theRelayPublishesTheCommandKeyedByLoanIdToLoanCommands() throws Exception {
        LoanId loan = new LoanId(UUID.randomUUID());
        var command = new SagaMessages.ApplyPaymentToLoan(SagaId.newId(), CommandId.newId(), PaymentId.newId(), loan,
            new Money(new BigDecimal("12.50"), Currency.getInstance("EUR")), LocalDate.parse("2030-01-15"));
        var outbox = new InMemoryOutbox();
        outbox.add(new PaymentsEnvelopes(MAPPER).applyPaymentToLoan(command, Instant.now()), Instant.now());

        new OutboxRelay(outbox, template(), Duration.ofSeconds(10)).poll();

        var records = read("loan.commands.v1", loan.toString(), 1);
        assertThat(records).hasSize(1);
        assertThat(MAPPER.readTree(records.get(0).value()).get("id").asText()).isEqualTo(command.commandId().toString());
        assertThat(records.get(0).headers().lastHeader("ce_type")).isNotNull();
    }

    @Test
    void aPoisonReplyGoesToTheDeadLetterTopicWithoutRetryAndTheNextReplyIsStillHandled() throws Exception {
        KafkaTemplate<String, String> kafka = template();
        List<HandleLoanReply.Reply> handled = new CopyOnWriteArrayList<>();
        Set<UUID> inbox = new HashSet<>();
        var listener = new LoanReplyListener(handled::add, inbox::add, TransactionOperations.withoutTransaction(), MAPPER);
        var props = new ContainerProperties(KafkaTopics.LOAN_REPLIES);
        props.setMessageListener((MessageListener<String, String>) listener::onReply);
        var container = new ConcurrentMessageListenerContainer<>(
            new DefaultKafkaConsumerFactory<String, String>(consumerProps("payments-test-" + UUID.randomUUID())), props);
        container.setCommonErrorHandler(KafkaErrorHandling.errorHandler(kafka));
        container.start();
        try {
            String poisonKey = "poison-" + UUID.randomUUID();
            kafka.send(KafkaTopics.LOAN_REPLIES, poisonKey, "this is not json").get();
            UUID saga = UUID.randomUUID();
            kafka.send(KafkaTopics.LOAN_REPLIES, "ok-" + saga, """
                {"id":"%s","type":"loan.PaymentRejectedByLoan.v1","time":"2030-01-15T10:00:00Z","data":
                 {"sagaId":"%s","commandId":"%s","paymentId":"%s","loanId":"%s","reason":"LOAN_CLOSED"}}
                """.formatted(UUID.randomUUID(), saga, UUID.randomUUID(), UUID.randomUUID(), UUID.randomUUID())).get();

            var dead = read("loan.replies.v1.dlt", poisonKey, 1);

            assertThat(dead).hasSize(1);
            assertThat(dead.get(0).value()).isEqualTo("this is not json");
            long deadline = System.nanoTime() + Duration.ofSeconds(30).toNanos();
            while (handled.isEmpty() && System.nanoTime() < deadline) {
                Thread.sleep(100);
            }
            assertThat(handled).singleElement().satisfies(reply -> assertThat(reply.sagaId()).isEqualTo(new SagaId(saga)));
        } finally {
            container.stop();
        }
    }
}
