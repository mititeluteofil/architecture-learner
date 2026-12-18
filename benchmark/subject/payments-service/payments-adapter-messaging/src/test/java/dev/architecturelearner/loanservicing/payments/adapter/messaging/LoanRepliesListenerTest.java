package dev.architecturelearner.loanservicing.payments.adapter.messaging;

import com.fasterxml.jackson.databind.ObjectMapper;
import dev.architecturelearner.loanservicing.payments.application.port.in.HandleLoanReply;
import dev.architecturelearner.loanservicing.payments.domain.model.Money;
import dev.architecturelearner.loanservicing.payments.domain.model.RejectionReason;
import org.junit.jupiter.api.Test;
import org.mockito.ArgumentCaptor;

import java.math.BigDecimal;
import java.util.Currency;
import java.util.List;
import java.util.UUID;

import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;
import static org.mockito.ArgumentMatchers.any;
import static org.mockito.Mockito.mock;
import static org.mockito.Mockito.never;
import static org.mockito.Mockito.verify;

/** ADR-0023 / ADR-0024: replies from loan-service become saga input; anything unreadable goes to the DLT. */
class LoanRepliesListenerTest {

    private static final UUID MESSAGE = UUID.fromString("0190a1b2-0000-7000-8000-0000000000d2");
    private static final UUID COMMAND = UUID.fromString("0190a1b2-0000-7000-8000-0000000000e1");
    private static final UUID SAGA = UUID.fromString("0190a1b2-0000-7000-8000-0000000000e2");
    private static final UUID PAYMENT = UUID.fromString("0190a1b2-0000-7000-8000-0000000000b1");
    private static final Currency EUR = Currency.getInstance("EUR");

    private final HandleLoanReply handler = mock(HandleLoanReply.class);
    private final LoanRepliesListener listener = new LoanRepliesListener(handler, new ObjectMapper());

    private static String envelope(String type, String data) {
        return """
                {"id":"%s","type":"%s","source":"/loan-service","subject":"x","time":"2026-03-01T10:00:00Z",
                 "data":%s}""".formatted(MESSAGE, type, data);
    }

    private static String ids() {
        return "\"commandId\":\"%s\",\"sagaId\":\"%s\",\"paymentId\":\"%s\",\"loanId\":\"%s\""
                .formatted(COMMAND, SAGA, PAYMENT, UUID.randomUUID());
    }

    private HandleLoanReply.Reply handled() {
        ArgumentCaptor<HandleLoanReply.Reply> reply = ArgumentCaptor.forClass(HandleLoanReply.Reply.class);
        verify(handler).handle(org.mockito.ArgumentMatchers.eq(MESSAGE), reply.capture());
        return reply.getValue();
    }

    @Test
    void anAppliedReplyKeepsTheEnvelopeIdForTheInboxAndTheAmountsAsMoney() {
        listener.onMessage(envelope("loan.PaymentAppliedToLoan.v1", "{" + ids()
                + ",\"applied\":{\"amount\":\"80.00\",\"currency\":\"EUR\"},"
                + "\"excess\":{\"amount\":\"20.00\",\"currency\":\"EUR\"}}"));

        assertThat(handled()).isEqualTo(new HandleLoanReply.Applied(COMMAND, SAGA, PAYMENT,
                new Money(new BigDecimal("80.00"), EUR), new Money(new BigDecimal("20.00"), EUR)));
    }

    @Test
    void aRejectedReplyCarriesItsReason() {
        listener.onMessage(envelope("loan.PaymentRejectedByLoan.v1", "{" + ids() + ",\"reason\":\"LOAN_CLOSED\"}"));

        assertThat(handled()).isEqualTo(new HandleLoanReply.Rejected(COMMAND, SAGA, PAYMENT,
                RejectionReason.LOAN_CLOSED));
    }

    @Test
    void aReplyOfAnUnknownTypeIsIgnored() {
        listener.onMessage(envelope("loan.SomethingNew.v1", "{}"));

        verify(handler, never()).handle(any(), any());
    }

    @Test
    void whatIsNotAReplyIsMalformedSoItIsNotRetried() {
        for (String bad : List.of("not json", "[]", "{}", "{\"id\":\"" + MESSAGE + "\",\"type\":\"loan.PaymentAppliedToLoan.v1\"}",
                envelope("loan.PaymentAppliedToLoan.v1", "{" + ids() + "}"),
                envelope("loan.PaymentRejectedByLoan.v1", "{" + ids() + ",\"reason\":\"BECAUSE\"}"),
                envelope("loan.PaymentAppliedToLoan.v1", "{" + ids()
                        + ",\"applied\":{\"amount\":\"x\",\"currency\":\"EUR\"},"
                        + "\"excess\":{\"amount\":\"0\",\"currency\":\"EUR\"}}"))) {
            assertThatThrownBy(() -> listener.onMessage(bad)).as(bad).isInstanceOf(MalformedMessageException.class);
        }
        verify(handler, never()).handle(any(), any());
    }
}
