package dev.architecturelearner.loanservicing.loan.bootstrap;

import com.fasterxml.jackson.databind.JsonNode;
import com.fasterxml.jackson.databind.ObjectMapper;
import dev.architecturelearner.loanservicing.loan.adapter.messaging.EventEnvelopeSerializer;
import dev.architecturelearner.loanservicing.loan.adapter.messaging.KafkaTopics;
import dev.architecturelearner.loanservicing.loan.adapter.messaging.Outbox;
import dev.architecturelearner.loanservicing.loan.adapter.messaging.OutboxRelay;
import dev.architecturelearner.loanservicing.loan.application.port.in.ApplyPayment;
import org.apache.kafka.clients.consumer.ConsumerConfig;
import org.apache.kafka.clients.consumer.ConsumerRecord;
import org.apache.kafka.clients.consumer.KafkaConsumer;
import org.apache.kafka.common.serialization.StringDeserializer;
import org.junit.jupiter.api.BeforeEach;
import org.junit.jupiter.api.Test;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.boot.WebApplicationType;
import org.springframework.boot.builder.SpringApplicationBuilder;
import org.springframework.boot.test.context.SpringBootTest;
import org.springframework.boot.test.web.client.TestRestTemplate;
import org.springframework.context.ConfigurableApplicationContext;
import org.springframework.jdbc.core.simple.JdbcClient;
import org.springframework.kafka.core.KafkaTemplate;
import org.springframework.transaction.support.TransactionTemplate;

import java.time.Duration;
import java.time.Instant;
import java.util.ArrayList;
import java.util.List;
import java.util.Map;
import java.util.Set;
import java.util.UUID;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import java.util.concurrent.Future;
import java.util.concurrent.TimeUnit;
import java.util.function.Predicate;

import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

/**
 * ADR-0020 / ADR-0021 against a real Postgres and a real Kafka: order per loan, at-least-once with the same
 * envelope id after a crash, and no event lost when the application stops between commit and publish.
 * The scheduled relay is idle in tests; these tests drive {@link OutboxRelay#poll()} themselves.
 */
@SpringBootTest(webEnvironment = SpringBootTest.WebEnvironment.RANDOM_PORT)
class OutboxRelayKafkaTest {

    private final ObjectMapper json = new ObjectMapper();

    @Autowired
    TestRestTemplate rest;
    @Autowired
    JdbcClient jdbc;
    @Autowired
    OutboxRelay relay;
    @Autowired
    Outbox outbox;
    @Autowired
    KafkaTemplate<String, String> kafka;
    @Autowired
    EventEnvelopeSerializer serializer;
    @Autowired
    TransactionTemplate transaction;
    @Autowired
    ApplyPayment applyPayment;

    @BeforeEach
    void startFromAnEmptyOutbox() {
        // Rows other tests left unpublished are not this test's business.
        jdbc.sql("UPDATE outbox SET published_at = now() WHERE published_at IS NULL").update();
    }

    private record Received(String key, JsonNode envelope, int partition) {
        String type() {
            return envelope.get("type").asText();
        }

        String id() {
            return envelope.get("id").asText();
        }
    }

    private long unpublished(Set<UUID> loans) {
        return jdbc.sql("SELECT count(*) FROM outbox WHERE published_at IS NULL AND aggregate_id IN (:ids)")
                .param("ids", List.copyOf(loans)).query(Long.class).single();
    }

    /** Reads {@code loan.events.v1} from the start until {@code enough} accepts what was received for the loans. */
    private List<Received> consume(Set<UUID> loans, Predicate<List<Received>> enough) {
        Map<String, Object> config = Map.of(
                ConsumerConfig.BOOTSTRAP_SERVERS_CONFIG, TestInfrastructure.kafkaBootstrapServers(),
                ConsumerConfig.GROUP_ID_CONFIG, "test-" + UUID.randomUUID(),
                ConsumerConfig.AUTO_OFFSET_RESET_CONFIG, "earliest",
                ConsumerConfig.KEY_DESERIALIZER_CLASS_CONFIG, StringDeserializer.class,
                ConsumerConfig.VALUE_DESERIALIZER_CLASS_CONFIG, StringDeserializer.class);
        Set<String> keys = new java.util.HashSet<>();
        loans.forEach(l -> keys.add(l.toString()));
        List<Received> received = new ArrayList<>();
        try (KafkaConsumer<String, String> consumer = new KafkaConsumer<>(config)) {
            consumer.subscribe(List.of(KafkaTopics.LOAN_EVENTS));
            Instant deadline = Instant.now().plusSeconds(60);
            while (Instant.now().isBefore(deadline) && !enough.test(received)) {
                for (ConsumerRecord<String, String> record : consumer.poll(Duration.ofMillis(500))) {
                    if (keys.contains(record.key())) {
                        try {
                            received.add(new Received(record.key(), json.readTree(record.value()),
                                    record.partition()));
                        } catch (Exception e) {
                            throw new IllegalStateException(e);
                        }
                    }
                }
            }
        }
        return received;
    }

    private void relayUntilPublished(Set<UUID> loans, OutboxRelay... relays) {
        Instant deadline = Instant.now().plusSeconds(60);
        while (unpublished(loans) > 0 && Instant.now().isBefore(deadline)) {
            for (OutboxRelay r : relays) {
                r.poll();
            }
        }
        assertThat(unpublished(loans)).as("unpublished outbox rows").isZero();
    }

    @Test
    void aLoansEventsArriveInOrderAndKeyedByTheLoan() {
        ApiClient api = new ApiClient(rest, applyPayment);
        String loan = api.originate();
        api.activate(loan);
        api.pay(loan, "5000.00");
        api.close(loan);
        UUID id = ApiClient.idOf(loan);

        relayUntilPublished(Set.of(id), relay);
        List<Received> received = consume(Set.of(id), r -> r.size() >= 5);

        // PaymentApplied and LoanPaidInFull come from one transaction, and still keep their order.
        assertThat(received).extracting(Received::type).containsExactly("loan.LoanOriginated.v1",
                "loan.LoanActivated.v1", "loan.PaymentApplied.v1", "loan.LoanPaidInFull.v1", "loan.LoanClosed.v1");
        assertThat(received).extracting(Received::key).containsOnly(id.toString());
        assertThat(received).extracting(Received::partition).containsOnly(received.get(0).partition());
        JsonNode envelope = received.get(2).envelope();
        assertThat(envelope.get("subject").asText()).isEqualTo(id.toString());
        assertThat(envelope.get("source").asText()).isEqualTo("/loan-service");
        assertThat(envelope.get("dataschema").asText()).endsWith("PaymentApplied.v1.json");
        assertThat(envelope.get("data").get("applied").get("amount").asText()).isEqualTo("1239.32");
        assertThat(envelope.get("data").get("excess").get("amount").asText()).isEqualTo("3760.68");
    }

    @Test
    void severalLoansRelayedByTwoRelaysAtOnceStayInOrderPerLoan() throws Exception {
        ApiClient api = new ApiClient(rest, applyPayment);
        Set<UUID> loans = new java.util.LinkedHashSet<>();
        for (int i = 0; i < 6; i++) {
            String loan = api.originate();
            api.activate(loan);
            api.pay(loan, "100.00");
            loans.add(ApiClient.idOf(loan));
        }
        // A second replica: same database, same topic.
        OutboxRelay other = new OutboxRelay(outbox, kafka, serializer, transaction);
        ExecutorService pool = Executors.newFixedThreadPool(2);
        try {
            List<Future<?>> runs = List.of(
                    pool.submit(() -> relayUntilPublished(loans, relay)),
                    pool.submit(() -> relayUntilPublished(loans, other)));
            for (Future<?> run : runs) {
                run.get(90, TimeUnit.SECONDS);
            }
        } finally {
            pool.shutdownNow();
        }

        List<Received> received = consume(loans, r -> r.size() >= loans.size() * 3);

        for (UUID loan : loans) {
            assertThat(received.stream().filter(r -> r.key().equals(loan.toString())).map(Received::type))
                    .as("events of " + loan)
                    .containsExactly("loan.LoanOriginated.v1", "loan.LoanActivated.v1", "loan.PaymentApplied.v1");
        }
    }

    @Test
    void aCrashAfterTheSendButBeforeMarkingPublishedSendsAgainWithTheSameId() {
        ApiClient api = new ApiClient(rest);
        String loan = api.originate();
        UUID id = ApiClient.idOf(loan);

        Outbox crashing = new Outbox() {
            @Override
            public List<Message> lockBatch(int limit) {
                return outbox.lockBatch(limit);
            }

            @Override
            public void markPublished(UUID row) {
                throw new IllegalStateException("process died after the send");
            }

            @Override
            public void recordFailure(UUID row) {
                outbox.recordFailure(row);
            }

            @Override
            public int deletePublishedBefore(Instant cutoff) {
                return outbox.deletePublishedBefore(cutoff);
            }
        };
        OutboxRelay doomed = new OutboxRelay(crashing, kafka, serializer, transaction);

        assertThatThrownBy(doomed::poll).hasMessage("process died after the send");
        assertThat(unpublished(Set.of(id))).as("the row is still unpublished after the crash").isEqualTo(1);

        relayUntilPublished(Set.of(id), relay);
        List<Received> received = consume(Set.of(id), r -> r.size() >= 2);

        // At-least-once, not exactly-once: the event is there twice, and the id lets a consumer tell.
        assertThat(received).hasSize(2);
        assertThat(received).extracting(Received::type).containsOnly("loan.LoanOriginated.v1");
        assertThat(received.get(0).id()).isEqualTo(received.get(1).id());
    }

    @Test
    void anApplicationRestartedBetweenCommitAndPublishLosesNothing() throws Exception {
        ApiClient api = new ApiClient(rest);
        String loan = api.originate();
        api.activate(loan);
        UUID id = ApiClient.idOf(loan);
        // This application's relay is idle, so the events are committed and unpublished. Now it "dies".
        assertThat(unpublished(Set.of(id))).isEqualTo(2);

        try (ConfigurableApplicationContext restarted = new SpringApplicationBuilder(LoanServiceApplication.class)
                .web(WebApplicationType.SERVLET)
                .run("--server.port=0", "--loan.outbox.relay.initial-delay=PT0S", "--loan.outbox.relay.interval=PT0.2S")) {
            List<Received> received = consume(Set.of(id), r -> r.size() >= 2);

            assertThat(received).extracting(Received::type)
                    .containsExactly("loan.LoanOriginated.v1", "loan.LoanActivated.v1");
            Instant deadline = Instant.now().plusSeconds(30);
            while (unpublished(Set.of(id)) > 0 && Instant.now().isBefore(deadline)) {
                Thread.sleep(100);
            }
            assertThat(unpublished(Set.of(id))).isZero();
            assertThat(restarted.isRunning()).isTrue();
        }
    }
}
