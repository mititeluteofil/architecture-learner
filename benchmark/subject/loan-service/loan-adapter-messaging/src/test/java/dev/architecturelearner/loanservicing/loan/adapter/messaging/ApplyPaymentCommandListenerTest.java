package dev.architecturelearner.loanservicing.loan.adapter.messaging;

import com.fasterxml.jackson.databind.JsonNode;
import com.fasterxml.jackson.databind.ObjectMapper;
import dev.architecturelearner.loanservicing.loan.application.port.in.ApplyPayment;
import dev.architecturelearner.loanservicing.loan.domain.error.CurrencyMismatch;
import dev.architecturelearner.loanservicing.loan.domain.error.IllegalTransition;
import dev.architecturelearner.loanservicing.loan.domain.error.InvalidAmount;
import dev.architecturelearner.loanservicing.loan.domain.error.LoanNotFound;
import dev.architecturelearner.loanservicing.loan.domain.model.Money;
import dev.architecturelearner.loanservicing.loan.domain.model.PaymentApplication;
import dev.architecturelearner.loanservicing.loan.domain.model.PaymentId;
import org.junit.jupiter.api.BeforeEach;
import org.junit.jupiter.api.Test;
import org.mockito.ArgumentCaptor;
import org.springframework.transaction.support.SimpleTransactionStatus;
import org.springframework.transaction.support.TransactionCallback;
import org.springframework.transaction.support.TransactionOperations;

import java.math.BigDecimal;
import java.util.ArrayList;
import java.util.Currency;
import java.util.HashSet;
import java.util.List;
import java.util.Set;
import java.util.UUID;

import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;
import static org.mockito.ArgumentMatchers.any;
import static org.mockito.Mockito.mock;
import static org.mockito.Mockito.never;
import static org.mockito.Mockito.reset;
import static org.mockito.Mockito.times;
import static org.mockito.Mockito.verify;
import static org.mockito.Mockito.when;

/** ADR-0023 / ADR-0024: a command is applied once, answered through the outbox, and a bad one never loops. */
class ApplyPaymentCommandListenerTest {

    private static final Currency EUR = Currency.getInstance("EUR");
    private static final UUID LOAN = UUID.fromString("0190a1b2-0000-7000-8000-0000000000c1");
    private static final UUID COMMAND = UUID.fromString("0190a1b2-0000-7000-8000-0000000000e1");

    private record Reply(UUID loanId, String type, JsonNode data) {
    }

    private final ObjectMapper json = new ObjectMapper();
    private final ApplyPayment applyPayment = mock(ApplyPayment.class);
    private final Set<UUID> inbox = new HashSet<>();
    private final List<Reply> replies = new ArrayList<>();
    private ApplyPaymentCommandListener listener;

    @BeforeEach
    void listener() {
        listener = new ApplyPaymentCommandListener(applyPayment, inbox::add, (loanId, type, data) -> {
            try {
                replies.add(new Reply(loanId, type, json.readTree(data)));
            } catch (Exception e) {
                throw new IllegalStateException(e);
            }
        }, new RollbackingTransaction(), json);
    }

    /** What a database transaction does to the inbox and the outbox when the work fails: it takes both back. */
    private final class RollbackingTransaction implements TransactionOperations {
        @Override
        public <T> T execute(TransactionCallback<T> action) {
            Set<UUID> inboxBefore = new HashSet<>(inbox);
            int repliesBefore = replies.size();
            try {
                return action.doInTransaction(new SimpleTransactionStatus());
            } catch (RuntimeException e) {
                inbox.retainAll(inboxBefore);
                while (replies.size() > repliesBefore) {
                    replies.remove(replies.size() - 1);
                }
                throw e;
            }
        }
    }

    private static Money eur(String amount) {
        return new Money(new BigDecimal(amount), EUR);
    }

    private String envelope(UUID commandId, UUID loan, String amount) {
        return """
                {"id":"%s","type":"loan.ApplyPaymentToLoan.v1","source":"/payments-service","subject":"%s",
                 "time":"2026-03-01T10:00:00Z","data":{"commandId":"%s","sagaId":"%s","paymentId":"%s","loanId":"%s",
                 "amount":{"amount":"%s","currency":"EUR"},"receivedOn":"2026-03-01"}}"""
                .formatted(UUID.randomUUID(), loan, commandId, UUID.randomUUID(), UUID.randomUUID(), loan, amount);
    }

    private void applies(String applied, String excess) {
        when(applyPayment.handle(any())).thenAnswer(call -> new PaymentApplication(
                ((ApplyPayment.Command) call.getArgument(0)).paymentId(), eur(applied), eur(excess), List.of()));
    }

    @Test
    void anAppliedPaymentIsAnsweredWithTheAppliedAndExcessAmounts() {
        applies("80.00", "20.00");

        listener.onMessage(envelope(COMMAND, LOAN, "100.00"));

        ArgumentCaptor<ApplyPayment.Command> command = ArgumentCaptor.forClass(ApplyPayment.Command.class);
        verify(applyPayment).handle(command.capture());
        assertThat(command.getValue().loanId().value()).isEqualTo(LOAN);
        assertThat(command.getValue().amount()).isEqualTo(eur("100.00"));
        assertThat(replies).singleElement().satisfies(reply -> {
            assertThat(reply.loanId()).isEqualTo(LOAN);
            assertThat(reply.type()).isEqualTo("loan.PaymentAppliedToLoan.v1");
            assertThat(reply.data().get("commandId").asText()).isEqualTo(COMMAND.toString());
            assertThat(reply.data().get("applied").get("amount").asText()).isEqualTo("80.00");
            assertThat(reply.data().get("excess").get("amount").asText()).isEqualTo("20.00");
        });
    }

    @Test
    void aRedeliveredCommandIsAppliedAndAnsweredOnlyOnce() {
        applies("100.00", "0.00");
        String message = envelope(COMMAND, LOAN, "100.00");

        listener.onMessage(message);
        listener.onMessage(message);

        verify(applyPayment, times(1)).handle(any());
        assertThat(replies).hasSize(1);
    }

    @Test
    void aResendIsTheSameCommandIdInANewEnvelopeAndStillOnlyOnce() {
        applies("100.00", "0.00");

        listener.onMessage(envelope(COMMAND, LOAN, "100.00"));
        listener.onMessage(envelope(COMMAND, LOAN, "100.00"));

        verify(applyPayment, times(1)).handle(any());
    }

    @Test
    void eachDomainRefusalBecomesARejectionWithItsReason() {
        record Case(RuntimeException failure, String reason) {
        }
        for (Case c : List.of(
                new Case(new LoanNotFound(LOAN), "NOT_FOUND"),
                new Case(new CurrencyMismatch(EUR, Currency.getInstance("USD")), "CURRENCY_MISMATCH"),
                new Case(new IllegalTransition("CLOSED", "PAYMENT"), "LOAN_CLOSED"))) {
            replies.clear();
            inbox.clear();
            reset(applyPayment);
            when(applyPayment.handle(any())).thenThrow(c.failure());

            listener.onMessage(envelope(COMMAND, LOAN, "100.00"));

            assertThat(replies).as(c.reason()).singleElement().satisfies(reply -> {
                assertThat(reply.type()).isEqualTo("loan.PaymentRejectedByLoan.v1");
                assertThat(reply.data().get("reason").asText()).isEqualTo(c.reason());
                assertThat(reply.data().get("commandId").asText()).isEqualTo(COMMAND.toString());
            });
        }
    }

    @Test
    void aLoanIdThatIsNotAV7UuidIsNotFoundWithoutAskingTheLoan() {
        listener.onMessage(envelope(COMMAND, UUID.fromString("00000000-0000-4000-8000-000000000001"), "100.00"));

        verify(applyPayment, never()).handle(any());
        assertThat(replies).singleElement()
                .satisfies(reply -> assertThat(reply.data().get("reason").asText()).isEqualTo("NOT_FOUND"));
    }

    @Test
    void anAmountTheReplyCannotDescribeGoesToTheDeadLetterTopic() {
        when(applyPayment.handle(any())).thenThrow(new InvalidAmount("zero"));

        assertThatThrownBy(() -> listener.onMessage(envelope(COMMAND, LOAN, "100.00")))
                .isInstanceOf(MalformedMessageException.class);
        assertThat(replies).isEmpty();
    }

    @Test
    void messagesThatAreNotCommandsAreMalformed() {
        for (String bad : List.of("not json", "{}", "{\"data\":[]}",
                "{\"data\":{\"commandId\":\"nope\"}}",
                envelope(COMMAND, LOAN, "abc"))) {
            assertThatThrownBy(() -> listener.onMessage(bad)).as(bad).isInstanceOf(MalformedMessageException.class);
        }
        verify(applyPayment, never()).handle(any());
        assertThat(replies).isEmpty();
        assertThat(inbox).isEmpty();
    }
}
