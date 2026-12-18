package dev.architecturelearner.loanservicing.loan.adapter.messaging;

import com.fasterxml.jackson.databind.ObjectMapper;
import dev.architecturelearner.loanservicing.loan.application.port.out.OutboxStore;
import dev.architecturelearner.loanservicing.loan.application.port.out.OutboxStore.OutboxMessage;
import org.apache.kafka.common.errors.RecordTooLargeException;
import org.apache.kafka.common.errors.TimeoutException;
import org.junit.jupiter.api.Test;

import java.time.Instant;
import java.util.ArrayList;
import java.util.List;
import java.util.UUID;

import static org.assertj.core.api.Assertions.assertThat;

class OutboxRelayTest {

    private static final class FakeStore implements OutboxStore {
        final List<OutboxMessage> pending;
        final List<UUID> published = new ArrayList<>();
        final List<UUID> failed = new ArrayList<>();
        int requestedLimit;

        FakeStore(List<OutboxMessage> pending) {
            this.pending = pending;
        }

        @Override
        public void relayBatch(int limit, BatchHandler handler) {
            requestedLimit = limit;
            handler.handle(pending, new Outcomes() {
                @Override public void published(UUID id) { published.add(id); }
                @Override public void failed(UUID id) { failed.add(id); }
            });
        }

        @Override
        public int deletePublishedBefore(Instant cutoff) {
            return 0;
        }
    }

    private record Sent(String topic, String key, String value) {}

    private final List<Sent> sent = new ArrayList<>();
    private final EventEnvelopeSerializer serializer = new EventEnvelopeSerializer(new ObjectMapper());

    private final UUID loanA = UUID.randomUUID();
    private final UUID loanB = UUID.randomUUID();
    private final OutboxMessage a1 = message(loanA, 1);
    private final OutboxMessage a2 = message(loanA, 2);
    private final OutboxMessage b1 = message(loanB, 3);

    private static OutboxMessage message(UUID loan, int second) {
        return new OutboxMessage(UUID.randomUUID(), "loan", loan, "loan.LoanActivated.v1", "{\"loanId\":\"" + loan + "\"}",
                Instant.parse("2024-05-01T10:00:00Z").plusSeconds(second), 0);
    }

    private OutboxRelay relay(FakeStore store, EventSender sender) {
        return new OutboxRelay(store, sender, serializer, KafkaTopics.LOAN_EVENTS);
    }

    private EventSender recording() {
        return (topic, key, value) -> sent.add(new Sent(topic, key, value));
    }

    @Test
    void sendsInOrderKeyedByLoanAndMarksPublished() {
        FakeStore store = new FakeStore(List.of(a1, b1, a2));
        relay(store, recording()).relay();

        assertThat(store.requestedLimit).isEqualTo(100);
        assertThat(store.published).containsExactly(a1.id(), b1.id(), a2.id());
        assertThat(store.failed).isEmpty();
        assertThat(sent).extracting(Sent::topic).containsOnly("loan.events.v1");
        assertThat(sent).extracting(Sent::key).containsExactly(loanA.toString(), loanB.toString(), loanA.toString());
        assertThat(sent.get(0).value()).isEqualTo(serializer.serialize(a1));
    }

    @Test
    void aFailedSendCountsAnAttemptAndHoldsBackThatLoansLaterEventsOnly() {
        FakeStore store = new FakeStore(List.of(a1, b1, a2));
        EventSender failsForA = (topic, key, value) -> {
            if (key.equals(loanA.toString())) {
                throw new RecordTooLargeException("too big");
            }
            sent.add(new Sent(topic, key, value));
        };
        relay(store, failsForA).relay();

        assertThat(store.failed).containsExactly(a1.id());
        assertThat(store.published).containsExactly(b1.id());
    }

    @Test
    void aBrokerOutageStopsTheBatch() {
        FakeStore store = new FakeStore(List.of(a1, b1, a2));
        relay(store, (topic, key, value) -> {
            throw new java.util.concurrent.ExecutionException(new TimeoutException("broker down"));
        }).relay();

        assertThat(store.failed).containsExactly(a1.id());
        assertThat(store.published).isEmpty();
    }

    @Test
    void aStoreFailureDoesNotEscapeTheScheduler() {
        OutboxStore broken = new OutboxStore() {
            @Override public void relayBatch(int limit, BatchHandler handler) { throw new IllegalStateException("db down"); }
            @Override public int deletePublishedBefore(Instant cutoff) { return 0; }
        };
        new OutboxRelay(broken, recording(), serializer, KafkaTopics.LOAN_EVENTS).relay();
        assertThat(sent).isEmpty();
    }

    @Test
    void theLoanEventsTopicHasSixPartitions() {
        assertThat(KafkaTopics.loanEvents().name()).isEqualTo("loan.events.v1");
        assertThat(KafkaTopics.loanEvents().numPartitions()).isEqualTo(6);
    }
}
