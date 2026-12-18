package dev.architecturelearner.loanservicing.payments.adapter.messaging;

import com.fasterxml.jackson.databind.JsonNode;
import com.fasterxml.jackson.databind.ObjectMapper;
import dev.architecturelearner.loanservicing.payments.application.port.in.HandleLoanEvent;
import dev.architecturelearner.loanservicing.payments.application.port.in.HandleLoanReply;
import dev.architecturelearner.loanservicing.payments.application.port.out.OutboxStore;
import dev.architecturelearner.loanservicing.payments.application.port.out.OutboxStore.OutboxMessage;
import dev.architecturelearner.loanservicing.payments.domain.model.RejectionReason;
import org.junit.jupiter.api.Test;

import java.math.BigDecimal;
import java.time.Instant;
import java.util.ArrayList;
import java.util.Currency;
import java.util.List;
import java.util.UUID;

import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

/** Envelope, topic routing and message parsing, without a broker. */
class PaymentsMessagingTest {

    private final ObjectMapper mapper = new ObjectMapper();

    // ---- envelope ----

    @Test
    void theEnvelopeCarriesTheOutboxRowIdAndThePaymentsSource() throws Exception {
        UUID id = UUID.randomUUID();
        UUID loan = UUID.randomUUID();
        OutboxMessage row = new OutboxMessage(id, "payment", loan, "payments.PaymentCompleted.v1",
                "{\"paymentId\":\"x\"}", Instant.parse("2030-01-10T10:00:00Z"), 0);

        JsonNode envelope = mapper.readTree(new EventEnvelopeSerializer(mapper).serialize(row));

        assertThat(envelope.get("id").asText()).isEqualTo(id.toString());
        assertThat(envelope.get("type").asText()).isEqualTo("payments.PaymentCompleted.v1");
        assertThat(envelope.get("source").asText()).isEqualTo("/payments-service");
        assertThat(envelope.get("subject").asText()).isEqualTo(loan.toString());
        assertThat(envelope.get("dataschema").asText()).endsWith("/events/payments/PaymentCompleted.v1.json");
        assertThat(envelope.get("data").get("paymentId").asText()).isEqualTo("x");
    }

    // ---- routing ----

    @Test
    void theSagaCommandGoesToTheLoanAndEverythingElseIsAPaymentEvent() {
        assertThat(KafkaTopics.topicFor("payments.ApplyPaymentToLoan.v1")).isEqualTo("loan.commands.v1");
        for (String type : List.of("payments.RefundRequested.v1", "payments.PaymentCompleted.v1",
                "payments.PaymentRefunded.v1")) {
            assertThat(KafkaTopics.topicFor(type)).isEqualTo("payment.events.v1");
        }
    }

    @Test
    void theRelaySendsEachRowToItsTopicKeyedByTheLoan() {
        List<String[]> sent = new ArrayList<>();
        OutboxRelay relay = new OutboxRelay(null, (topic, key, value) -> sent.add(new String[] {topic, key}),
                new EventEnvelopeSerializer(mapper), message -> KafkaTopics.topicFor(message.eventType()));
        UUID loan = UUID.randomUUID();
        List<OutboxMessage> batch = List.of(
                new OutboxMessage(UUID.randomUUID(), "payment", loan, "payments.ApplyPaymentToLoan.v1", "{}",
                        Instant.now(), 0),
                new OutboxMessage(UUID.randomUUID(), "payment", loan, "payments.PaymentCompleted.v1", "{}",
                        Instant.now(), 0));
        List<UUID> published = new ArrayList<>();

        relay.sendBatch(batch, new OutboxStore.Outcomes() {
            @Override
            public void published(UUID messageId) {
                published.add(messageId);
            }

            @Override
            public void failed(UUID messageId) {
                throw new AssertionError("send should work");
            }
        });

        assertThat(sent).extracting(s -> s[0]).containsExactly("loan.commands.v1", "payment.events.v1");
        assertThat(sent).extracting(s -> s[1]).containsOnly(loan.toString());
        assertThat(published).hasSize(2);
    }

    // ---- replies ----

    private String reply(String type, String data) {
        return "{\"id\":\"" + UUID.nameUUIDFromBytes(data.getBytes()) + "\",\"type\":\"" + type
                + "\",\"source\":\"/loan-service\",\"data\":" + data + "}";
    }

    private static final String IDS = "\"sagaId\":\"%s\",\"commandId\":\"%s\",\"paymentId\":\"%s\",\"loanId\":\"%s\"";

    private String ids() {
        return IDS.formatted(UUID.randomUUID(), UUID.randomUUID(), UUID.randomUUID(), UUID.randomUUID());
    }

    @Test
    void anAppliedReplyIsParsedWithItsEnvelopeIdAsTheInboxKey() {
        List<HandleLoanReply.Reply> seen = new ArrayList<>();
        var listener = new LoanRepliesListener(seen::add, mapper);
        String message = reply("loan.PaymentAppliedToLoan.v1", "{" + ids() + ",\"applied\":{\"amount\":\"80.00\","
                + "\"currency\":\"EUR\"},\"excess\":{\"amount\":\"20.00\",\"currency\":\"EUR\"}}");

        listener.onMessage(message);

        assertThat(seen).singleElement().isInstanceOfSatisfying(HandleLoanReply.Applied.class, applied -> {
            assertThat(applied.applied().amount()).isEqualByComparingTo(new BigDecimal("80.00"));
            assertThat(applied.excess().amount()).isEqualByComparingTo(new BigDecimal("20.00"));
            assertThat(applied.messageId()).isNotEqualTo(applied.commandId());
        });
    }

    @Test
    void aRejectedReplyIsParsed() {
        List<HandleLoanReply.Reply> seen = new ArrayList<>();

        new LoanRepliesListener(seen::add, mapper).onMessage(
                reply("loan.PaymentRejectedByLoan.v1", "{" + ids() + ",\"reason\":\"CURRENCY_MISMATCH\"}"));

        assertThat(seen).singleElement().isInstanceOfSatisfying(HandleLoanReply.Rejected.class,
                rejected -> assertThat(rejected.reason()).isEqualTo(RejectionReason.CURRENCY_MISMATCH));
    }

    @Test
    void unknownReplyTypesAreIgnoredAndBrokenOnesAreMalformed() {
        List<HandleLoanReply.Reply> seen = new ArrayList<>();
        var listener = new LoanRepliesListener(seen::add, mapper);

        listener.onMessage(reply("loan.SomethingElse.v1", "{}"));
        assertThat(seen).isEmpty();
        assertThatThrownBy(() -> listener.onMessage("not json")).isInstanceOf(MalformedMessage.class);
        assertThatThrownBy(() -> listener.onMessage(reply("loan.PaymentRejectedByLoan.v1",
                "{" + ids() + ",\"reason\":\"BECAUSE\"}"))).isInstanceOf(MalformedMessage.class);
        assertThatThrownBy(() -> listener.onMessage(reply("loan.PaymentAppliedToLoan.v1", "{}")))
                .isInstanceOf(MalformedMessage.class);
        assertThat(seen).isEmpty();
    }

    // ---- loan events ----

    @Test
    void lifecycleEventsBecomeStateUpdatesAndOthersAreSkipped() {
        List<HandleLoanEvent.Command> seen = new ArrayList<>();
        var listener = new LoanEventsListener(seen::add, mapper);
        UUID loan = UUID.randomUUID();

        listener.onMessage(reply("loan.LoanOriginated.v1", "{\"loanId\":\"" + loan
                + "\",\"principal\":{\"amount\":\"1000.00\",\"currency\":\"EUR\"}}"));
        listener.onMessage(reply("loan.LoanActivated.v1", "{\"loanId\":\"" + loan + "\"}"));
        listener.onMessage(reply("loan.PaymentApplied.v1", "{\"loanId\":\"" + loan + "\"}"));
        listener.onMessage(reply("loan.LoanCured.v1", "{\"loanId\":\"" + loan + "\"}"));

        assertThat(seen).extracting(HandleLoanEvent.Command::state).containsExactly("DRAFT", "ACTIVE", "ACTIVE");
        assertThat(seen.get(0).currency()).isEqualTo(Currency.getInstance("EUR"));
        assertThat(seen.get(1).currency()).isNull();
    }

    @Test
    void aBrokenLoanEventIsMalformed() {
        var listener = new LoanEventsListener(c -> { }, mapper);

        assertThatThrownBy(() -> listener.onMessage(reply("loan.LoanOriginated.v1", "{\"loanId\":\"x\"}")))
                .isInstanceOf(MalformedMessage.class);
    }
}
