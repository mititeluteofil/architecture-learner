package dev.architecturelearner.loanservicing.payments.adapter.messaging;

import com.fasterxml.jackson.databind.ObjectMapper;
import dev.architecturelearner.loanservicing.payments.application.port.in.TrackLoan;
import org.junit.jupiter.api.Test;

import java.util.Currency;
import java.util.UUID;

import static org.assertj.core.api.Assertions.assertThatThrownBy;
import static org.mockito.ArgumentMatchers.any;
import static org.mockito.Mockito.mock;
import static org.mockito.Mockito.never;
import static org.mockito.Mockito.verify;

/** ADR-0022: loan events only keep the local {@code loan_view} up to date. */
class LoanEventsListenerTest {

    private static final UUID MESSAGE = UUID.fromString("0190a1b2-0000-7000-8000-0000000000d9");
    private static final UUID LOAN = UUID.fromString("0190a1b2-0000-7000-8000-0000000000c1");

    private final TrackLoan trackLoan = mock(TrackLoan.class);
    private final LoanEventsListener listener = new LoanEventsListener(trackLoan, new ObjectMapper());

    private static String envelope(String type, String data) {
        return "{\"id\":\"%s\",\"type\":\"%s\",\"data\":%s}".formatted(MESSAGE, type, data);
    }

    @Test
    void originationGivesTheDraftStateAndTheCurrency() {
        listener.onMessage(envelope("loan.LoanOriginated.v1",
                "{\"loanId\":\"" + LOAN + "\",\"principal\":{\"amount\":\"1200.00\",\"currency\":\"EUR\"}}"));

        verify(trackLoan).handle(MESSAGE, new TrackLoan.LoanChange(LOAN, "DRAFT", Currency.getInstance("EUR")));
    }

    @Test
    void lifecycleEventsGiveTheStateTheyLeadTo() {
        listener.onMessage(envelope("loan.LoanActivated.v1", "{\"loanId\":\"" + LOAN + "\"}"));
        listener.onMessage(envelope("loan.LoanCured.v1", "{\"loanId\":\"" + LOAN + "\"}"));

        verify(trackLoan, org.mockito.Mockito.times(2)).handle(MESSAGE, new TrackLoan.LoanChange(LOAN, "ACTIVE", null));
    }

    @Test
    void eventsThatDoNotChangeTheViewAreSkipped() {
        listener.onMessage(envelope("loan.PaymentApplied.v1", "{\"loanId\":\"" + LOAN + "\"}"));

        verify(trackLoan, never()).handle(any(), any());
    }

    @Test
    void whatIsUnreadableIsMalformed() {
        assertThatThrownBy(() -> listener.onMessage("nope")).isInstanceOf(MalformedMessageException.class);
        assertThatThrownBy(() -> listener.onMessage("{}")).isInstanceOf(MalformedMessageException.class);
        assertThatThrownBy(() -> listener.onMessage(envelope("loan.LoanActivated.v1", "{\"loanId\":\"zzz\"}")))
                .isInstanceOf(MalformedMessageException.class);
    }
}
