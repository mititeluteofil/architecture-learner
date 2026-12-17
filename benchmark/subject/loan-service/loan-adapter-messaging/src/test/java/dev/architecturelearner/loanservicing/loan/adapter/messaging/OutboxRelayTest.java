package dev.architecturelearner.loanservicing.loan.adapter.messaging;

import com.fasterxml.jackson.databind.JsonNode;
import com.fasterxml.jackson.databind.ObjectMapper;
import org.apache.kafka.clients.consumer.ConsumerRecord;
import org.junit.jupiter.api.Test;

import java.time.Duration;
import java.time.Instant;
import java.util.ArrayList;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;
import java.util.Set;
import java.util.UUID;
import java.util.stream.Collectors;

import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

class OutboxRelayTest {

    private static final ObjectMapper MAPPER = new ObjectMapper();

    private final InMemoryOutbox outbox = new InMemoryOutbox();
    private final EventEnvelopeSerializer envelopes = new EventEnvelopeSerializer(MAPPER);

    private OutboxRelay relay() {
        return new OutboxRelay(outbox, envelopes, KafkaTestSupport.template(), Duration.ofSeconds(10));
    }

    private InMemoryOutbox.Row add(UUID loan, String type, int sequence) {
        return outbox.add(loan, type, "{\"loanId\":\"" + loan + "\",\"sequence\":" + sequence + "}",
            Instant.now().plusMillis(sequence));
    }

    @Test
    void eventsArriveInOrderPerLoan() throws Exception {
        UUID a = UUID.randomUUID();
        UUID b = UUID.randomUUID();
        UUID c = UUID.randomUUID();
        int sequence = 0;
        for (int round = 0; round < 5; round++) {
            for (UUID loan : List.of(a, b, c)) {
                add(loan, "loan.PaymentApplied.v1", sequence++);
            }
        }

        relay().poll();

        var records = KafkaTestSupport.read(Set.of(a.toString(), b.toString(), c.toString()), 15,
            Duration.ofSeconds(30));
        assertThat(records).hasSize(15);
        Map<String, List<Integer>> perLoan = new LinkedHashMap<>();
        for (ConsumerRecord<String, String> record : records) {
            JsonNode envelope = MAPPER.readTree(record.value());
            assertThat(envelope.get("subject").asText()).isEqualTo(record.key());
            perLoan.computeIfAbsent(record.key(), k -> new ArrayList<>()).add(envelope.at("/data/sequence").asInt());
        }
        assertThat(perLoan).hasSize(3);
        perLoan.values().forEach(sequences -> assertThat(sequences).isSorted().hasSize(5));
        // Same loan, same key, so same partition.
        assertThat(records.stream().collect(Collectors.groupingBy(ConsumerRecord::key,
            Collectors.mapping(ConsumerRecord::partition, Collectors.toSet())))).allSatisfy((k, p) ->
            assertThat(p).hasSize(1));
        assertThat(outbox.rows).allSatisfy(row -> assertThat(row.publishedAt).isNotNull());
    }

    @Test
    void theRecordIsTheEnvelopeKeyedByLoanId() throws Exception {
        UUID loan = UUID.randomUUID();
        var row = add(loan, "loan.LoanActivated.v1", 0);

        relay().poll();

        var records = KafkaTestSupport.read(Set.of(loan.toString()), 1, Duration.ofSeconds(30));
        assertThat(records).hasSize(1);
        JsonNode envelope = MAPPER.readTree(records.get(0).value());
        assertThat(envelope.get("id").asText()).isEqualTo(row.message.id().toString());
        assertThat(envelope.get("type").asText()).isEqualTo("loan.LoanActivated.v1");
        assertThat(envelope.get("source").asText()).isEqualTo("/loan-service");
        assertThat(envelope.get("dataschema").asText()).isEqualTo("contracts/events/loan/LoanActivated.v1.json");
        assertThat(records.get(0).topic()).isEqualTo("loan.events.v1");
    }

    /** At-least-once (ADR-0020): the broker acked, the process died before the mark, so the next poll resends. */
    @Test
    void aCrashAfterSendingButBeforeMarkingProducesADuplicate() {
        UUID loan = UUID.randomUUID();
        var row = add(loan, "loan.LoanOriginated.v1", 0);
        OutboxRelay relay = relay();
        outbox.crashBeforeMark = true;

        assertThatThrownBy(() -> outbox.relayBatch(100, message -> {
            // What the relay does, but without the poll() safety net that swallows the crash.
            relayOnce(message);
        })).isInstanceOf(IllegalStateException.class);
        assertThat(row.publishedAt).isNull();

        outbox.crashBeforeMark = false;
        relay.poll();

        assertThat(row.publishedAt).isNotNull();
        var records = KafkaTestSupport.read(Set.of(loan.toString()), 2, Duration.ofSeconds(30));
        assertThat(records).as("the same event is on the topic twice").hasSize(2);
        List<String> ids = records.stream().map(r -> idOf(r.value())).toList();
        assertThat(ids).containsOnly(row.message.id().toString());
    }

    @Test
    void aFailedSendIncrementsAttemptsAndStopsTheBatch() {
        UUID loan = UUID.randomUUID();
        var first = add(loan, "loan.LoanOriginated.v1", 0);
        var second = add(loan, "loan.LoanActivated.v1", 1);
        OutboxRelay unreachable = new OutboxRelay(outbox, envelopes, KafkaTestSupport.template("localhost:1"),
            Duration.ofSeconds(2));

        unreachable.poll();

        assertThat(first.attempts).isEqualTo(1);
        assertThat(second.attempts).isZero();
        assertThat(first.publishedAt).isNull();
        assertThat(second.publishedAt).isNull();
        assertThat(outbox.handlerCalls).as("the batch stopped at the first failure").isEqualTo(1);

        relay().poll();

        assertThat(first.publishedAt).isNotNull();
        assertThat(second.publishedAt).isNotNull();
    }

    private void relayOnce(OutboxMessage message) throws Exception {
        String value = envelopes.envelope(message.id(), message.eventType(), message.aggregateId(),
            message.occurredAt(), message.payload());
        KafkaTestSupport.template().send(KafkaTopics.LOAN_EVENTS, message.aggregateId().toString(), value)
            .get(10, java.util.concurrent.TimeUnit.SECONDS);
    }

    private static String idOf(String envelope) {
        try {
            return MAPPER.readTree(envelope).get("id").asText();
        } catch (Exception e) {
            throw new IllegalStateException(e);
        }
    }
}
