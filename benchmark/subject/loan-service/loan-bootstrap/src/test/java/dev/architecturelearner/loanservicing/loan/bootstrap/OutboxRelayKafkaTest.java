package dev.architecturelearner.loanservicing.loan.bootstrap;

import com.fasterxml.jackson.databind.JsonNode;
import com.fasterxml.jackson.databind.ObjectMapper;
import com.networknt.schema.JsonSchemaFactory;
import com.networknt.schema.SpecVersion;
import dev.architecturelearner.loanservicing.loan.application.port.in.ApplyPayment;
import dev.architecturelearner.loanservicing.loan.domain.model.LoanId;
import dev.architecturelearner.loanservicing.loan.domain.model.Money;
import dev.architecturelearner.loanservicing.loan.domain.model.PaymentId;
import org.apache.kafka.clients.consumer.ConsumerRecord;
import org.junit.jupiter.api.Test;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.boot.test.context.SpringBootTest;
import org.springframework.boot.test.web.client.TestRestTemplate;
import org.springframework.http.HttpEntity;
import org.springframework.http.HttpHeaders;
import org.springframework.http.MediaType;
import org.springframework.http.ResponseEntity;
import org.springframework.test.annotation.DirtiesContext;
import org.springframework.test.context.DynamicPropertyRegistry;
import org.springframework.test.context.DynamicPropertySource;

import javax.sql.DataSource;
import java.nio.file.Files;
import java.math.BigDecimal;
import java.nio.file.Path;
import java.time.Duration;
import java.time.Instant;
import java.time.LocalDate;
import java.util.ArrayList;
import java.util.Currency;
import java.util.List;
import java.util.Map;
import java.util.Set;
import java.util.TreeMap;
import java.util.UUID;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import java.util.concurrent.Future;
import java.util.stream.Collectors;

import static org.assertj.core.api.Assertions.assertThat;

/**
 * The running relay (ADR-0020, ADR-0021) against a real Kafka broker. The context is closed afterwards: a cached
 * context would keep relaying the shared database and steal rows from later tests.
 */
@DirtiesContext(classMode = DirtiesContext.ClassMode.AFTER_CLASS)
@SpringBootTest(webEnvironment = SpringBootTest.WebEnvironment.RANDOM_PORT, properties = {
        "loan.messaging.enabled=true", "loan.outbox.relay.interval=PT0.1S"})
class OutboxRelayKafkaTest {

    private static final Path SCHEMAS = Path.of(System.getProperty("basedir", "."))
            .resolve("../../contracts/events/loan").toAbsolutePath().normalize();

    @DynamicPropertySource
    static void kafka(DynamicPropertyRegistry registry) {
        registry.add("spring.kafka.bootstrap-servers", KafkaSupport::bootstrapServers);
    }

    @Autowired TestRestTemplate rest;
    @Autowired ObjectMapper mapper;
    @Autowired DataSource dataSource;
    @Autowired ApplyPayment applyPayment;

    private ResponseEntity<String> post(String path, String key, String body) {
        HttpHeaders headers = new HttpHeaders();
        headers.setContentType(MediaType.APPLICATION_JSON);
        if (key != null) {
            headers.set("Idempotency-Key", key);
        }
        return rest.postForEntity(path, new HttpEntity<>(body, headers), String.class);
    }

    /** Originate, activate and pay twice; returns the loan id. */
    private String lifecycle() throws Exception {
        String originate = """
                {"borrowerId":"%s","principal":{"amount":"1000.00","currency":"EUR"},
                 "annualInterestRatePercent":"12","termMonths":3,"firstDueDate":"%s"}
                """.formatted(UUID.randomUUID(), LocalDate.now().plusMonths(1));
        ResponseEntity<String> created = post("/v1/loans", UUID.randomUUID().toString(), originate);
        String location = created.getHeaders().getLocation().toString();
        post(location + "/activation", null, null);
        // P6: payments no longer come in over HTTP; the use case is what the command handler runs.
        LoanId id = new LoanId(UUID.fromString(mapper.readTree(created.getBody()).get("id").asText()));
        Money hundred = new Money(new BigDecimal("100.00"), Currency.getInstance("EUR"));
        applyPayment.execute(new ApplyPayment.Command(id, PaymentId.newId(), hundred));
        applyPayment.execute(new ApplyPayment.Command(id, PaymentId.newId(), hundred));
        return mapper.readTree(created.getBody()).get("id").asText();
    }

    @Test
    void eventsArriveInOrderPerLoanOnOnePartitionKeyedByLoanId() throws Exception {
        ExecutorService pool = Executors.newFixedThreadPool(3);
        Set<String> loans;
        try {
            List<Future<String>> futures = new ArrayList<>();
            for (int i = 0; i < 3; i++) {
                futures.add(pool.submit(this::lifecycle));
            }
            loans = new java.util.HashSet<>();
            for (Future<String> future : futures) {
                loans.add(future.get());
            }
        } finally {
            pool.shutdownNow();
        }

        List<ConsumerRecord<String, String>> all = KafkaSupport.consume(records -> records.stream()
                .filter(r -> loans.contains(r.key())).count() >= 12, Duration.ofSeconds(60));
        Map<String, List<ConsumerRecord<String, String>>> byLoan = all.stream().filter(r -> loans.contains(r.key()))
                .collect(Collectors.groupingBy(ConsumerRecord::key, TreeMap::new, Collectors.toList()));

        assertThat(byLoan.keySet()).isEqualTo(new TreeMap<>(loans.stream().collect(Collectors.toMap(l -> l, l -> 1))).keySet());
        var schemaFactory = JsonSchemaFactory.getInstance(SpecVersion.VersionFlag.V202012);
        for (var entry : byLoan.entrySet()) {
            List<ConsumerRecord<String, String>> records = entry.getValue();
            assertThat(records.stream().map(r -> KafkaSupport.envelope(r).get("type").asText()).toList())
                    .containsExactly("loan.LoanOriginated.v1", "loan.LoanActivated.v1", "loan.PaymentApplied.v1",
                            "loan.PaymentApplied.v1");
            assertThat(records.stream().map(ConsumerRecord::partition).distinct()).hasSize(1);
            List<Instant> times = records.stream()
                    .map(r -> Instant.parse(KafkaSupport.envelope(r).get("time").asText())).toList();
            assertThat(times).isSorted();
            for (ConsumerRecord<String, String> record : records) {
                JsonNode envelope = KafkaSupport.envelope(record);
                assertThat(envelope.get("subject").asText()).isEqualTo(entry.getKey());
                assertThat(envelope.get("source").asText()).isEqualTo("/loan-service");
                String type = envelope.get("type").asText().replaceFirst("^loan\\.", "");
                var schema = schemaFactory.getSchema(Files.readString(SCHEMAS.resolve(type + ".json")));
                assertThat(schema.validate(envelope.get("data"))).as(record.value()).isEmpty();
            }
        }
        assertThat(KafkaSupport.partitionCount()).isEqualTo(6);

        TestDb db = new TestDb(dataSource);
        for (String loan : loans) {
            long deadline = System.nanoTime() + Duration.ofSeconds(20).toNanos();
            while (db.count("SELECT count(*) FROM outbox WHERE aggregate_id = ?::uuid AND published_at IS NULL", loan) > 0
                    && System.nanoTime() < deadline) {
                Thread.sleep(100);
            }
            assertThat(db.count("SELECT count(*) FROM outbox WHERE aggregate_id = ?::uuid AND published_at IS NOT NULL",
                    loan)).isEqualTo(4);
        }
    }
}
