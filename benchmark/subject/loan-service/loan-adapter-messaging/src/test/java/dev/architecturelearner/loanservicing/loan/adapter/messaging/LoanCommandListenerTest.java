package dev.architecturelearner.loanservicing.loan.adapter.messaging;

import com.fasterxml.jackson.databind.JsonNode;
import com.fasterxml.jackson.databind.ObjectMapper;
import dev.architecturelearner.loanservicing.loan.application.port.in.ApplyPayment;
import dev.architecturelearner.loanservicing.loan.domain.error.ConcurrentModification;
import dev.architecturelearner.loanservicing.loan.domain.error.CurrencyMismatch;
import dev.architecturelearner.loanservicing.loan.domain.error.DomainException;
import dev.architecturelearner.loanservicing.loan.domain.error.IllegalTransition;
import dev.architecturelearner.loanservicing.loan.domain.error.InvalidAmount;
import dev.architecturelearner.loanservicing.loan.domain.error.LoanNotFound;
import dev.architecturelearner.loanservicing.loan.domain.model.LoanId;
import dev.architecturelearner.loanservicing.loan.domain.model.Money;
import dev.architecturelearner.loanservicing.loan.domain.model.PaymentApplication;
import dev.architecturelearner.loanservicing.loan.domain.model.PaymentId;
import org.apache.kafka.clients.consumer.ConsumerRecord;
import org.junit.jupiter.api.Test;
import org.springframework.transaction.support.SimpleTransactionStatus;
import org.springframework.transaction.support.TransactionCallback;
import org.springframework.transaction.support.TransactionOperations;

import java.math.BigDecimal;
import java.time.Clock;
import java.time.Instant;
import java.time.LocalDate;
import java.time.ZoneOffset;
import java.util.ArrayList;
import java.util.Currency;
import java.util.HashSet;
import java.util.List;
import java.util.Set;
import java.util.UUID;

import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

/** The command consumer without Kafka or a database: a fake transaction restores the inbox and outbox on rollback. */
class LoanCommandListenerTest {

    private static final ObjectMapper MAPPER = new ObjectMapper();
    private static final Currency EUR = Currency.getInstance("EUR");
    private static final Clock CLOCK = Clock.fixed(Instant.parse("2030-01-15T10:00:00Z"), ZoneOffset.UTC);

    private record Reply(UUID aggregateId, String type, JsonNode data) {}

    private final Set<UUID> inbox = new HashSet<>();
    private final List<Reply> replies = new ArrayList<>();
    private final List<ApplyPayment.Command> applied = new ArrayList<>();
    private DomainException failure;
    private int transactions;

    private final TransactionOperations transaction = new TransactionOperations() {
        @Override
        public <T> T execute(TransactionCallback<T> action) {
            transactions++;
            Set<UUID> inboxBefore = new HashSet<>(inbox);
            List<Reply> repliesBefore = new ArrayList<>(replies);
            try {
                return action.doInTransaction(new SimpleTransactionStatus());
            } catch (RuntimeException e) {
                inbox.clear();
                inbox.addAll(inboxBefore);
                replies.clear();
                replies.addAll(repliesBefore);
                throw e;
            }
        }
    };

    private final LoanCommandListener listener = new LoanCommandListener(command -> {
        applied.add(command);
        if (failure != null) {
            throw failure;
        }
        return new PaymentApplication(command.paymentId(), command.amount(), Money.zero(EUR), List.of());
    }, inbox::add, (aggregateId, type, payload, headers) -> {
        try {
            replies.add(new Reply(aggregateId, type, MAPPER.readTree(payload)));
        } catch (Exception e) {
            throw new IllegalStateException(e);
        }
    }, transaction, MAPPER, CLOCK);

    private final UUID messageId = UUID.randomUUID();
    private final LoanId loan = LoanId.newId();

    private ApplyPaymentToLoanMessage command(String loanId, String amount, String currency) {
        return new ApplyPaymentToLoanMessage(messageId, UUID.randomUUID(), messageId, UUID.randomUUID(), loanId,
            amount, currency, LocalDate.parse("2030-01-15"));
    }

    private ApplyPaymentToLoanMessage command() {
        return command(loan.toString(), "100.00", "EUR");
    }

    @Test
    void appliedPaymentIsRepliedToThroughTheOutboxInTheSameTransaction() {
        listener.handle(command());

        assertThat(applied).hasSize(1);
        assertThat(applied.get(0).amount()).isEqualTo(new Money(new BigDecimal("100"), EUR));
        assertThat(inbox).containsExactly(messageId);
        assertThat(replies).hasSize(1);
        Reply reply = replies.get(0);
        assertThat(reply.type()).isEqualTo("loan.PaymentAppliedToLoan.v1");
        assertThat(reply.aggregateId()).isEqualTo(loan.value());
        assertThat(reply.data().at("/applied/amount").asText()).isEqualTo("100");
        assertThat(reply.data().at("/excess/amount").asText()).isEqualTo("0");
        assertThat(reply.data().get("commandId").asText()).isEqualTo(messageId.toString());
        assertThat(transactions).isEqualTo(1);
    }

    @Test
    void aDuplicateCommandIsASilentNoOp() {
        listener.handle(command());
        listener.handle(command());

        assertThat(applied).hasSize(1);
        assertThat(replies).hasSize(1);
    }

    @Test
    void aDomainErrorRollsBackAndRecordsInboxRowAndRejectionInASecondTransaction() {
        failure = new IllegalTransition("Closed", "Closed");

        listener.handle(command());

        assertThat(transactions).isEqualTo(2);
        assertThat(inbox).containsExactly(messageId);
        assertThat(replies).hasSize(1);
        assertThat(replies.get(0).type()).isEqualTo("loan.PaymentRejectedByLoan.v1");
        assertThat(replies.get(0).data().get("reason").asText()).isEqualTo("LOAN_CLOSED");

        listener.handle(command());
        assertThat(replies).as("the redelivered command is a duplicate now").hasSize(1);
        assertThat(applied).hasSize(1);
    }

    @Test
    void everyDomainErrorMapsToItsReason() {
        record Case(DomainException error, String reason) {}
        for (Case c : List.of(
            new Case(new LoanNotFound("x"), "NOT_FOUND"),
            new Case(new IllegalTransition("Closed", "Closed"), "LOAN_CLOSED"),
            new Case(new CurrencyMismatch("EUR", "USD"), "CURRENCY_MISMATCH"),
            new Case(new InvalidAmount("no exchange rate"), "CURRENCY_MISMATCH"))) {
            inbox.clear();
            replies.clear();
            failure = c.error();

            listener.handle(command());

            assertThat(replies).hasSize(1);
            assertThat(replies.get(0).data().get("reason").asText()).isEqualTo(c.reason());
        }
    }

    @Test
    void concurrentModificationIsRethrownSoKafkaRetries() {
        failure = new ConcurrentModification("x", 3);

        assertThatThrownBy(() -> listener.handle(command())).isInstanceOf(ConcurrentModification.class);

        assertThat(inbox).as("rolled back, so the retry is not a duplicate").isEmpty();
        assertThat(replies).isEmpty();
    }

    @Test
    void aLoanIdThatCannotExistIsNotFound() {
        listener.handle(command("not-a-uuid", "10", "EUR"));

        assertThat(applied).isEmpty();
        assertThat(replies).hasSize(1);
        assertThat(replies.get(0).data().get("reason").asText()).isEqualTo("NOT_FOUND");
        assertThat(replies.get(0).aggregateId()).as("keyed by the saga when the loan id is no uuid").isNotNull();
    }

    @Test
    void anUnusableAmountOrCurrencyIsRejected() {
        listener.handle(command(loan.toString(), "10.123", "EUR"));
        assertThat(replies.get(0).data().get("reason").asText()).isEqualTo("CURRENCY_MISMATCH");

        inbox.clear();
        replies.clear();
        listener.handle(command(loan.toString(), "10", "ZZZ-nope"));
        assertThat(replies.get(0).data().get("reason").asText()).isEqualTo("CURRENCY_MISMATCH");
        assertThat(applied).isEmpty();
    }

    @Test
    void aMessageThatIsNotAnEnvelopeIsMalformedAndAnUnknownTypeIsIgnored() {
        assertThatThrownBy(() -> listener.onCommand(new ConsumerRecord<>("loan.commands.v1", 0, 0, "k", "{nope")))
            .isInstanceOf(MalformedMessageException.class);
        assertThatThrownBy(() -> listener.onCommand(new ConsumerRecord<>("loan.commands.v1", 0, 0, "k",
            "{\"id\":\"" + UUID.randomUUID() + "\",\"type\":\"payment.ApplyPaymentToLoan.v1\",\"data\":{}}")))
            .isInstanceOf(MalformedMessageException.class);

        listener.onCommand(new ConsumerRecord<>("loan.commands.v1", 0, 0, "k",
            "{\"id\":\"" + UUID.randomUUID() + "\",\"type\":\"something.Else.v1\",\"data\":{}}"));
        assertThat(replies).isEmpty();
        assertThat(inbox).isEmpty();
    }

    @Test
    void theCommandEnvelopeIsParsedFromTheWire() {
        UUID saga = UUID.randomUUID();
        UUID payment = UUID.randomUUID();
        String json = """
            {"id":"%s","type":"payment.ApplyPaymentToLoan.v1","source":"/payments-service","subject":"%s",
             "time":"2030-01-15T10:00:00Z","dataschema":"contracts/messages/ApplyPaymentToLoan.v1.json",
             "data":{"sagaId":"%s","commandId":"%s","paymentId":"%s","loanId":"%s",
                     "amount":{"amount":"25.50","currency":"EUR"},"receivedOn":"2030-01-15"}}
            """.formatted(messageId, loan, saga, messageId, payment, loan);

        listener.onCommand(new ConsumerRecord<>("loan.commands.v1", 0, 0, loan.toString(), json));

        assertThat(applied).hasSize(1);
        assertThat(applied.get(0).loanId()).isEqualTo(loan);
        assertThat(applied.get(0).paymentId()).isEqualTo(new PaymentId(payment));
        assertThat(applied.get(0).amount()).isEqualTo(new Money(new BigDecimal("25.50"), EUR));
        assertThat(replies.get(0).data().get("sagaId").asText()).isEqualTo(saga.toString());
    }
}
