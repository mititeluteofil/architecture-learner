package dev.architecturelearner.loanservicing.loan.adapter.messaging;

import com.fasterxml.jackson.databind.ObjectMapper;
import org.apache.kafka.common.errors.NetworkException;
import org.apache.kafka.common.errors.RecordTooLargeException;
import org.junit.jupiter.api.BeforeEach;
import org.junit.jupiter.api.Test;
import org.mockito.ArgumentCaptor;
import org.springframework.kafka.core.KafkaTemplate;
import org.springframework.kafka.support.SendResult;
import org.springframework.transaction.support.TransactionOperations;

import java.util.UUID;
import java.util.concurrent.CompletableFuture;

import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatCode;
import static org.assertj.core.api.Assertions.assertThatThrownBy;
import static org.mockito.ArgumentMatchers.any;
import static org.mockito.ArgumentMatchers.eq;
import static org.mockito.Mockito.mock;
import static org.mockito.Mockito.times;
import static org.mockito.Mockito.verify;
import static org.mockito.Mockito.verifyNoInteractions;
import static org.mockito.Mockito.when;

class OutboxRelayTest {

    private final FakeOutbox outbox = new FakeOutbox();
    @SuppressWarnings("unchecked")
    private final KafkaTemplate<String, String> kafka = mock(KafkaTemplate.class);
    private final OutboxRelay relay = new OutboxRelay(outbox, kafka,
            new EventEnvelopeSerializer(new ObjectMapper()), TransactionOperations.withoutTransaction());

    private final UUID x = UUID.randomUUID();
    private final UUID y = UUID.randomUUID();

    @BeforeEach
    void kafkaAcknowledgesEverything() {
        when(kafka.send(any(String.class), any(String.class), any(String.class)))
                .thenReturn(CompletableFuture.completedFuture(mock(SendResult.class)));
    }

    private static CompletableFuture<SendResult<String, String>> failed(Throwable error) {
        return CompletableFuture.failedFuture(error);
    }

    @Test
    void sendsEachMessageKeyedByLoanInOrderAndMarksItPublished() {
        Outbox.Message x1 = FakeOutbox.message(x, "loan.LoanOriginated.v1");
        Outbox.Message y1 = FakeOutbox.message(y, "loan.LoanOriginated.v1");
        Outbox.Message x2 = FakeOutbox.message(x, "loan.LoanActivated.v1");
        outbox.pending.addAll(java.util.List.of(x1, y1, x2));

        int published = relay.poll();

        assertThat(published).isEqualTo(3);
        assertThat(outbox.published).containsExactly(x1.id(), y1.id(), x2.id());
        ArgumentCaptor<String> key = ArgumentCaptor.forClass(String.class);
        ArgumentCaptor<String> value = ArgumentCaptor.forClass(String.class);
        verify(kafka, times(3)).send(eq("loan.events.v1"), key.capture(), value.capture());
        assertThat(key.getAllValues()).containsExactly(x.toString(), y.toString(), x.toString());
        assertThat(value.getAllValues().get(2)).contains(x2.id().toString()).contains("loan.LoanActivated.v1");
        assertThat(outbox.failures).isEmpty();
    }

    @Test
    void anEmptyOutboxSendsNothing() {
        assertThat(relay.poll()).isZero();
        verifyNoInteractions(kafka);
    }

    @Test
    void aFailedSendIsCountedAndHoldsBackTheLaterEventsOfThatLoanOnly() {
        Outbox.Message x1 = FakeOutbox.message(x, "loan.LoanOriginated.v1");
        Outbox.Message y1 = FakeOutbox.message(y, "loan.LoanOriginated.v1");
        Outbox.Message x2 = FakeOutbox.message(x, "loan.LoanActivated.v1");
        outbox.pending.addAll(java.util.List.of(x1, y1, x2));
        when(kafka.send(eq("loan.events.v1"), eq(x.toString()), any(String.class)))
                .thenReturn(failed(new RecordTooLargeException("too big")));

        int published = relay.poll();

        assertThat(published).isEqualTo(1);
        assertThat(outbox.published).containsExactly(y1.id());
        assertThat(outbox.failures).containsOnlyKeys(x1.id()).containsEntry(x1.id(), 1);
        // x2 was never attempted: sending it would overtake x1.
        verify(kafka, times(2)).send(eq("loan.events.v1"), any(String.class), any(String.class));
    }

    @Test
    void aRetriableBrokerErrorEndsTheBatchSoAnOutageDoesNotHoldTheTransactionOpen() {
        Outbox.Message x1 = FakeOutbox.message(x, "loan.LoanOriginated.v1");
        Outbox.Message y1 = FakeOutbox.message(y, "loan.LoanOriginated.v1");
        outbox.pending.addAll(java.util.List.of(x1, y1));
        when(kafka.send(any(String.class), any(String.class), any(String.class)))
                .thenReturn(failed(new NetworkException("broker down")));

        int published = relay.poll();

        assertThat(published).isZero();
        assertThat(outbox.published).isEmpty();
        assertThat(outbox.failures).containsOnlyKeys(x1.id());
        verify(kafka, times(1)).send(any(String.class), any(String.class), any(String.class));
    }

    @Test
    void aSendThatTimesOutAlsoEndsTheBatch() {
        outbox.pending.addAll(java.util.List.of(FakeOutbox.message(x, "loan.LoanOriginated.v1"),
                FakeOutbox.message(y, "loan.LoanOriginated.v1")));
        when(kafka.send(any(String.class), any(String.class), any(String.class)))
                .thenReturn(failed(new java.util.concurrent.TimeoutException("no ack")));

        assertThat(relay.poll()).isZero();
        verify(kafka, times(1)).send(any(String.class), any(String.class), any(String.class));
    }

    @Test
    void aMessageThatCannotBeSerializedIsCountedAndSkipped() {
        Outbox.Message broken = new Outbox.Message(UUID.randomUUID(), "Loan", x, "loan.LoanOriginated.v1",
                "{not json", java.time.Instant.now());
        Outbox.Message y1 = FakeOutbox.message(y, "loan.LoanOriginated.v1");
        outbox.pending.addAll(java.util.List.of(broken, y1));

        assertThat(relay.poll()).isEqualTo(1);

        assertThat(outbox.failures).containsOnlyKeys(broken.id());
        assertThat(outbox.published).containsExactly(y1.id());
    }

    @Test
    void aDatabaseFailureAfterTheSendPropagatesSoTheTransactionRollsBack() {
        outbox.pending.add(FakeOutbox.message(x, "loan.LoanOriginated.v1"));
        outbox.markPublishedFails = new IllegalStateException("connection lost");

        assertThatThrownBy(relay::poll).hasMessage("connection lost");

        // The send happened and will happen again on the next poll: at-least-once.
        verify(kafka, times(1)).send(any(String.class), any(String.class), any(String.class));
        assertThat(outbox.failures).isEmpty();
    }

    @Test
    void theScheduledEntryPointSwallowsFailuresSoTheSchedulerKeepsRunning() {
        outbox.pending.add(FakeOutbox.message(x, "loan.LoanOriginated.v1"));
        outbox.markPublishedFails = new IllegalStateException("connection lost");

        assertThatCode(relay::scheduledPoll).doesNotThrowAnyException();
    }
}
