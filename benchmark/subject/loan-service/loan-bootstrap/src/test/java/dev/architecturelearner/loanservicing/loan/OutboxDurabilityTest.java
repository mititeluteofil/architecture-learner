package dev.architecturelearner.loanservicing.loan;

import com.fasterxml.jackson.databind.JsonNode;
import com.fasterxml.jackson.databind.ObjectMapper;
import dev.architecturelearner.loanservicing.loan.adapter.messaging.OutboxRelay;
import dev.architecturelearner.loanservicing.loan.application.port.in.OriginateLoan;
import dev.architecturelearner.loanservicing.loan.domain.model.BorrowerId;
import dev.architecturelearner.loanservicing.loan.domain.model.InterestRate;
import dev.architecturelearner.loanservicing.loan.domain.model.LoanId;
import dev.architecturelearner.loanservicing.loan.domain.model.Money;
import dev.architecturelearner.loanservicing.loan.domain.model.Term;
import org.apache.kafka.clients.consumer.ConsumerConfig;
import org.apache.kafka.clients.consumer.ConsumerRecord;
import org.apache.kafka.clients.consumer.KafkaConsumer;
import org.apache.kafka.common.serialization.StringDeserializer;
import org.junit.jupiter.api.Test;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.boot.test.context.SpringBootTest;
import org.springframework.jdbc.core.simple.JdbcClient;
import org.springframework.test.context.DynamicPropertyRegistry;
import org.springframework.test.context.DynamicPropertySource;
import org.testcontainers.kafka.KafkaContainer;

import java.math.BigDecimal;
import java.time.Duration;
import java.time.LocalDate;
import java.util.ArrayList;
import java.util.Currency;
import java.util.List;
import java.util.Map;
import java.util.UUID;

import static org.assertj.core.api.Assertions.assertThat;

/**
 * "Killing the app between commit and publish loses no event": the relay is off while the loan is committed (as if
 * the process died right after the commit), and the event still reaches Kafka once a relay runs.
 */
@SpringBootTest
class OutboxDurabilityTest {

    static final KafkaContainer KAFKA = new KafkaContainer("apache/kafka:3.8.0");

    static {
        KAFKA.start();
    }

    @DynamicPropertySource
    static void kafka(DynamicPropertyRegistry registry) {
        registry.add("spring.kafka.bootstrap-servers", KAFKA::getBootstrapServers);
    }

    @Autowired
    OriginateLoan originate;
    @Autowired
    OutboxRelay relay;
    @Autowired
    JdbcClient jdbc;

    @Test
    void anEventCommittedWhileTheRelayIsOffStillReachesKafkaOnceTheRelayRuns() throws Exception {
        LoanId id = originate.originate(new OriginateLoan.Command(new BorrowerId(UUID.randomUUID()),
            new Money(new BigDecimal("2500"), Currency.getInstance("EUR")), new InterestRate(new BigDecimal("4")),
            new Term(24), LocalDate.now().plusMonths(1)));

        // Committed, not yet relayed: the row is the only trace of the event.
        assertThat(jdbc.sql("SELECT count(*) FROM outbox WHERE aggregate_id = :id AND published_at IS NULL")
            .param("id", id.value()).query(Long.class).single()).isEqualTo(1);
        assertThat(read(id, Duration.ofSeconds(2))).as("nothing is published while the relay is off").isEmpty();

        relay.poll();

        List<ConsumerRecord<String, String>> records = read(id, Duration.ofSeconds(30));
        assertThat(records).hasSize(1);
        JsonNode envelope = new ObjectMapper().readTree(records.get(0).value());
        assertThat(records.get(0).topic()).isEqualTo("loan.events.v1");
        assertThat(records.get(0).key()).isEqualTo(id.toString());
        assertThat(envelope.get("type").asText()).isEqualTo("loan.LoanOriginated.v1");
        assertThat(envelope.get("subject").asText()).isEqualTo(id.toString());
        assertThat(envelope.at("/data/loanId").asText()).isEqualTo(id.toString());
        assertThat(jdbc.sql("SELECT count(*) FROM outbox WHERE aggregate_id = :id AND published_at IS NOT NULL")
            .param("id", id.value()).query(Long.class).single()).isEqualTo(1);
    }

    private static List<ConsumerRecord<String, String>> read(LoanId id, Duration wait) {
        List<ConsumerRecord<String, String>> found = new ArrayList<>();
        try (KafkaConsumer<String, String> consumer = new KafkaConsumer<>(Map.of(
            ConsumerConfig.BOOTSTRAP_SERVERS_CONFIG, KAFKA.getBootstrapServers(),
            ConsumerConfig.GROUP_ID_CONFIG, "durability-" + UUID.randomUUID(),
            ConsumerConfig.AUTO_OFFSET_RESET_CONFIG, "earliest",
            ConsumerConfig.KEY_DESERIALIZER_CLASS_CONFIG, StringDeserializer.class,
            ConsumerConfig.VALUE_DESERIALIZER_CLASS_CONFIG, StringDeserializer.class))) {
            consumer.subscribe(List.of("loan.events.v1"));
            long deadline = System.nanoTime() + wait.toNanos();
            while (System.nanoTime() < deadline && found.isEmpty()) {
                consumer.poll(Duration.ofMillis(500)).forEach(record -> {
                    if (record.key().equals(id.toString())) {
                        found.add(record);
                    }
                });
            }
        }
        return found;
    }
}
