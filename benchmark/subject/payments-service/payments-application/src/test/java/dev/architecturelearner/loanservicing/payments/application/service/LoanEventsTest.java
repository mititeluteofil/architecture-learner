package dev.architecturelearner.loanservicing.payments.application.service;

import dev.architecturelearner.loanservicing.payments.application.port.in.HandleLoanEvent;
import org.junit.jupiter.api.Test;

import java.util.UUID;

import static org.assertj.core.api.Assertions.assertThat;

/** loan_view is a cache (ADR-0022): filled from events, deduped by the inbox, never a gate for a payment. */
class LoanEventsTest extends UseCaseTest {

    @Test
    void anOriginatedLoanIsCachedWithItsCurrencyThenFollowsItsState() {
        loanEvents.handle(new HandleLoanEvent.Command(UUID.randomUUID(), LOAN, "DRAFT", EUR));
        loanEvents.handle(new HandleLoanEvent.Command(UUID.randomUUID(), LOAN, "ACTIVE", null));

        assertThat(loanViews.rows.get(LOAN).currency()).isEqualTo(EUR);
        assertThat(loanViews.rows.get(LOAN).state()).isEqualTo("ACTIVE");
    }

    @Test
    void aRedeliveredEventIsAppliedOnce() {
        UUID id = UUID.randomUUID();
        loanEvents.handle(new HandleLoanEvent.Command(id, LOAN, "DRAFT", EUR));
        loanEvents.handle(new HandleLoanEvent.Command(UUID.randomUUID(), LOAN, "ACTIVE", null));

        loanEvents.handle(new HandleLoanEvent.Command(id, LOAN, "DRAFT", EUR));

        assertThat(loanViews.rows.get(LOAN).state()).isEqualTo("ACTIVE");
    }

    @Test
    void aLoanNeverSeenOriginatedIsNotCached() {
        loanEvents.handle(new HandleLoanEvent.Command(UUID.randomUUID(), LOAN, "ACTIVE", null));

        assertThat(loanViews.rows).isEmpty();
    }

    @Test
    void aPaymentIsAcceptedWhateverTheCacheSays() {
        loanEvents.handle(new HandleLoanEvent.Command(UUID.randomUUID(), LOAN, "CLOSED", java.util.Currency.getInstance("USD")));

        var view = receive("10.00");

        assertThat(view.status()).isEqualTo(dev.architecturelearner.loanservicing.payments.application.port.in.GetPayment.Status.AWAITING_LOAN);
        assertThat(publisher.messages).hasSize(1);
    }
}
