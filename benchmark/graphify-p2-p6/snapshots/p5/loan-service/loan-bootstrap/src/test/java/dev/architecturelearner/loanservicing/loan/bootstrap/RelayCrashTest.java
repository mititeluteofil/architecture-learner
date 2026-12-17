package dev.architecturelearner.loanservicing.loan.bootstrap;

import com.fasterxml.jackson.databind.JsonNode;
import com.fasterxml.jackson.databind.ObjectMapper;
import dev.architecturelearner.loanservicing.loan.adapter.messaging.EventEnvelopeSerializer;
import dev.architecturelearner.loanservicing.loan.adapter.messaging.KafkaEventSender;
import dev.architecturelearner.loanservicing.loan.adapter.messaging.KafkaTopics;
import dev.architecturelearner.loanservicing.loan.adapter.messaging.OutboxRelay;
import dev.architecturelearner.loanservicing.loan.application.port.out.OutboxStore;
import dev.architecturelearner.loanservicing.loan.application.port.in.OriginateLoan;
import dev.architecturelearner.loanservicing.loan.domain.model.BorrowerId;
import dev.architecturelearner.loanservicing.loan.domain.model.InterestRate;
import dev.architecturelearner.loanservicing.loan.domain.model.Loan;
import dev.architecturelearner.loanservicing.loan.domain.model.Money;
import dev.architecturelearner.loanservicing.loan.domain.model.Term;
import org.apache.kafka.clients.consumer.ConsumerRecord;
import org.apache.kafka.clients.producer.ProducerConfig;
import org.apache.kafka.common.serialization.StringSerializer;
import org.junit.jupiter.api.BeforeEach;
import org.junit.jupiter.api.Test;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.boot.test.context.SpringBootTest;
import org.springframework.kafka.core.DefaultKafkaProducerFactory;
import org.springframework.kafka.core.KafkaTemplate;

import javax.sql.DataSource;
import java.math.BigDecimal;
import java.time.Duration;
import java.time.Instant;
import java.time.LocalDate;
import java.util.Currency;
import java.util.List;
import java.util.Map;
import java.util.UUID;

import static org.assertj.core.api.Assertions.assertThat;

/**
 * At-least-once (ADR-0020): if the relay dies after a send but before the batch commits, the event is sent again
 * with the same envelope {@code id}. This test documents that duplicate; consumers dedupe on {@code id} (ADR-0024).
 */
@SpringBootTest
class RelayCrashTest {

    @Autowired OriginateLoan originateLoan;
    @Autowired OutboxStore outboxStore;
    @Autowired ObjectMapper mapper;
    @Autowired DataSource dataSource;

    private TestDb db;

    @BeforeEach
    void setUp() {
        db = new TestDb(dataSource);
        db.execute("TRUNCATE outbox");
        KafkaSupport.createTopic(KafkaTopics.PARTITIONS);
    }

    @Test
    void aCrashAfterSendingButBeforeMarkingPublishedGivesADuplicateWithTheSameId() {
        Loan loan = originateLoan.execute(new OriginateLoan.Command(new BorrowerId(UUID.randomUUID()),
                new Money(new BigDecimal("500.00"), Currency.getInstance("EUR")), InterestRate.ofPercent("5"),
                new Term(2), LocalDate.now().plusMonths(1)));
        String loanId = loan.id().toString();

        KafkaTemplate<String, String> kafka = new KafkaTemplate<>(new DefaultKafkaProducerFactory<>(Map.of(
                ProducerConfig.BOOTSTRAP_SERVERS_CONFIG, KafkaSupport.bootstrapServers(),
                ProducerConfig.ACKS_CONFIG, "all",
                ProducerConfig.KEY_SERIALIZER_CLASS_CONFIG, StringSerializer.class,
                ProducerConfig.VALUE_SERIALIZER_CLASS_CONFIG, StringSerializer.class)));
        EventEnvelopeSerializer serializer = new EventEnvelopeSerializer(mapper);

        // The "process" dies once the whole batch was sent: the transaction never commits.
        OutboxStore dyingAfterSend = new OutboxStore() {
            @Override
            public void relayBatch(int limit, BatchHandler handler) {
                outboxStore.relayBatch(limit, (messages, outcomes) -> {
                    handler.handle(messages, outcomes);
                    throw new IllegalStateException("crash after send, before commit");
                });
            }

            @Override
            public int deletePublishedBefore(Instant cutoff) {
                return outboxStore.deletePublishedBefore(cutoff);
            }
        };
        new OutboxRelay(dyingAfterSend, new KafkaEventSender(kafka), serializer, KafkaTopics.LOAN_EVENTS).relay();
        assertThat(db.count("SELECT count(*) FROM outbox WHERE aggregate_id = ?::uuid AND published_at IS NULL",
                loanId)).isEqualTo(1);

        // The restarted relay finds the row still unpublished and sends it again.
        new OutboxRelay(outboxStore, new KafkaEventSender(kafka), serializer, KafkaTopics.LOAN_EVENTS).relay();
        assertThat(db.count("SELECT count(*) FROM outbox WHERE aggregate_id = ?::uuid AND published_at IS NOT NULL",
                loanId)).isEqualTo(1);

        List<ConsumerRecord<String, String>> received = KafkaSupport.consume(records -> records.stream()
                .filter(r -> loanId.equals(r.key())).count() >= 2, Duration.ofSeconds(60));
        List<JsonNode> envelopes = received.stream().filter(r -> loanId.equals(r.key()))
                .map(KafkaSupport::envelope).toList();

        assertThat(envelopes).hasSize(2);
        assertThat(envelopes.get(0).get("id").asText()).isEqualTo(envelopes.get(1).get("id").asText());
        assertThat(envelopes).extracting(e -> e.get("type").asText()).containsOnly("loan.LoanOriginated.v1");
    }
}
