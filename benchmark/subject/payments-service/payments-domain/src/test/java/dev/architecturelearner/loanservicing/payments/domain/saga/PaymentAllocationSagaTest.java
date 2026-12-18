package dev.architecturelearner.loanservicing.payments.domain.saga;

import dev.architecturelearner.loanservicing.payments.domain.model.CommandId;
import dev.architecturelearner.loanservicing.payments.domain.model.LoanId;
import dev.architecturelearner.loanservicing.payments.domain.model.Money;
import dev.architecturelearner.loanservicing.payments.domain.model.PaymentId;
import dev.architecturelearner.loanservicing.payments.domain.model.RefundCause;
import dev.architecturelearner.loanservicing.payments.domain.model.RejectionReason;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaInput.LoanApplied;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaInput.LoanRejected;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaInput.RefundDone;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaInput.Settle;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaInput.Start;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaInput.TimerFired;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaState.Applied;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaState.AwaitingLoan;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaState.Completed;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaState.Failed;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaState.Received;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaState.RefundPending;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaState.Refunded;
import org.junit.jupiter.api.Test;

import java.math.BigDecimal;
import java.time.Duration;
import java.time.Instant;
import java.util.Currency;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;
import java.util.UUID;

import static org.assertj.core.api.Assertions.assertThat;

class PaymentAllocationSagaTest {

    private static final Currency EUR = Currency.getInstance("EUR");
    private static final Instant T0 = Instant.parse("2030-01-15T10:00:00Z");
    private static final SagaPolicy POLICY = new SagaPolicy(Duration.ofMinutes(5), 3);
    private static final Money AMOUNT = eur("150");

    private static Money eur(String amount) {
        return new Money(new BigDecimal(amount), EUR);
    }

    private final PaymentAllocationSaga fresh = PaymentAllocationSaga.begin(PaymentId.newId(),
        new LoanId(UUID.randomUUID()), AMOUNT);
    private final CommandId command = fresh.commandId();

    private LoanApplied appliedInFull() {
        return new LoanApplied(command, AMOUNT, Money.zero(EUR));
    }

    private LoanApplied appliedWithExcess() {
        return new LoanApplied(command, eur("100"), eur("50"));
    }

    private LoanRejected rejected() {
        return new LoanRejected(command, RejectionReason.LOAN_CLOSED);
    }

    private PaymentAllocationSaga awaiting() {
        return fresh.handle(new Start(T0), POLICY).saga();
    }

    private PaymentAllocationSaga failed() {
        PaymentAllocationSaga saga = awaiting();
        Instant now = T0;
        for (int i = 0; i <= POLICY.maxResends(); i++) {
            now = now.plus(POLICY.timeout());
            saga = saga.handle(new TimerFired(now), POLICY).saga();
        }
        assertThat(saga.state()).isInstanceOf(Failed.class);
        return saga;
    }

    // ---- every state x every input -------------------------------------------------------------------------

    private Map<String, PaymentAllocationSaga> everyState() {
        Map<String, PaymentAllocationSaga> states = new LinkedHashMap<>();
        states.put("Received", fresh);
        states.put("AwaitingLoan", awaiting());
        PaymentAllocationSaga base = awaiting();
        states.put("Applied", new PaymentAllocationSaga(base.id(), base.paymentId(), base.loanId(), AMOUNT, command,
            new Applied(), 0, null, 0, AMOUNT, Money.zero(EUR), null, null));
        states.put("RefundPending(EXCESS)", new PaymentAllocationSaga(base.id(), base.paymentId(), base.loanId(),
            AMOUNT, command, new RefundPending(RefundCause.EXCESS), 0, null, 0, eur("100"), eur("50"), null, null));
        states.put("RefundPending(REJECTED)", new PaymentAllocationSaga(base.id(), base.paymentId(), base.loanId(),
            AMOUNT, command, new RefundPending(RefundCause.REJECTED), 0, null, 0, null, null,
            RejectionReason.LOAN_CLOSED, null));
        states.put("Completed", new PaymentAllocationSaga(base.id(), base.paymentId(), base.loanId(), AMOUNT, command,
            new Completed(), 0, null, 0, AMOUNT, Money.zero(EUR), null, null));
        states.put("Refunded", new PaymentAllocationSaga(base.id(), base.paymentId(), base.loanId(), AMOUNT, command,
            new Refunded(), 0, null, 0, null, null, RejectionReason.LOAN_CLOSED, null));
        states.put("Failed", failed());
        return states;
    }

    private Map<String, SagaInput> everyInput() {
        Map<String, SagaInput> inputs = new LinkedHashMap<>();
        inputs.put("Start", new Start(T0));
        inputs.put("LoanApplied(full)", appliedInFull());
        inputs.put("LoanApplied(excess)", appliedWithExcess());
        inputs.put("LoanRejected", rejected());
        inputs.put("Settle", new Settle());
        inputs.put("RefundDone", new RefundDone());
        inputs.put("TimerFired(expired)", new TimerFired(T0.plus(Duration.ofHours(1))));
        return inputs;
    }

    /** What a (state, input) pair does; every pair that is not here must be ignored. */
    private record Expect(String state, String step, Class<? extends SagaEffect> effect) {}

    private Map<String, Expect> expectations() {
        Map<String, Expect> e = new LinkedHashMap<>();
        e.put("Received|Start", new Expect("AWAITING_LOAN", "AWAITING_LOAN", SagaEffect.SendCommand.class));
        e.put("AwaitingLoan|LoanApplied(full)", new Expect("COMPLETED", "COMPLETED", SagaEffect.PublishCompleted.class));
        e.put("AwaitingLoan|LoanApplied(excess)",
            new Expect("REFUND_PENDING", "REFUND_EXCESS", SagaEffect.RequestRefund.class));
        e.put("AwaitingLoan|LoanRejected",
            new Expect("REFUND_PENDING", "REFUND_REJECTED", SagaEffect.RequestRefund.class));
        e.put("AwaitingLoan|TimerFired(expired)",
            new Expect("AWAITING_LOAN", "AWAITING_LOAN", SagaEffect.SendCommand.class));
        e.put("Applied|Settle", new Expect("COMPLETED", "COMPLETED", SagaEffect.PublishCompleted.class));
        e.put("RefundPending(EXCESS)|RefundDone",
            new Expect("COMPLETED", "COMPLETED", SagaEffect.PublishCompleted.class));
        e.put("RefundPending(REJECTED)|RefundDone",
            new Expect("REFUNDED", "REFUNDED", SagaEffect.PublishRefunded.class));
        // A reply that arrives after the saga gave up is honoured: the money must not stay stuck.
        e.put("Failed|LoanApplied(full)", new Expect("COMPLETED", "COMPLETED", SagaEffect.PublishCompleted.class));
        e.put("Failed|LoanApplied(excess)",
            new Expect("REFUND_PENDING", "REFUND_EXCESS", SagaEffect.RequestRefund.class));
        e.put("Failed|LoanRejected", new Expect("REFUND_PENDING", "REFUND_REJECTED", SagaEffect.RequestRefund.class));
        return e;
    }

    @Test
    void everyStateMeetsEveryInput() {
        Map<String, Expect> expectations = expectations();
        int checked = 0;
        for (var state : everyState().entrySet()) {
            for (var input : everyInput().entrySet()) {
                String key = state.getKey() + "|" + input.getKey();
                Transition transition = state.getValue().handle(input.getValue(), POLICY);
                Expect expected = expectations.get(key);
                if (expected == null) {
                    assertThat(transition.changed()).as(key + " is ignored").isFalse();
                    assertThat(transition.saga()).as(key).isEqualTo(state.getValue());
                    assertThat(transition.effects()).as(key).isEmpty();
                } else {
                    assertThat(transition.changed()).as(key).isTrue();
                    assertThat(transition.saga().state().code()).as(key).isEqualTo(expected.state());
                    assertThat(transition.saga().state().step()).as(key).isEqualTo(expected.step());
                    assertThat(transition.effects()).as(key).hasSize(1).first().isInstanceOf(expected.effect());
                }
                checked++;
            }
        }
        assertThat(checked).isEqualTo(8 * 7);
        assertThat(expectations.keySet()).allSatisfy(key -> {
            String[] parts = key.split("\\|");
            assertThat(everyState()).containsKey(parts[0]);
            assertThat(everyInput()).containsKey(parts[1]);
        });
    }

    // ---- the three paths -----------------------------------------------------------------------------------

    @Test
    void anExactPaymentCompletes() {
        Transition started = fresh.handle(new Start(T0), POLICY);
        assertThat(started.effects()).containsExactly(new SagaEffect.SendCommand());
        assertThat(started.saga().deadline()).isEqualTo(T0.plus(POLICY.timeout()));

        Transition replied = started.saga().handle(appliedInFull(), POLICY);

        assertThat(replied.saga().state()).isEqualTo(new Completed());
        assertThat(replied.effects()).containsExactly(new SagaEffect.PublishCompleted(AMOUNT, Money.zero(EUR)));
        assertThat(replied.saga().deadline()).isNull();
    }

    @Test
    void anOverpaymentRefundsTheExcessAndThenCompletes() {
        Transition replied = awaiting().handle(appliedWithExcess(), POLICY);

        assertThat(replied.saga().state()).isEqualTo(new RefundPending(RefundCause.EXCESS));
        assertThat(replied.effects()).containsExactly(new SagaEffect.RequestRefund(eur("50"), RefundCause.EXCESS));
        assertThat(replied.saga().applied()).isEqualTo(eur("100"));
        assertThat(replied.saga().excess()).isEqualTo(eur("50"));

        Transition refunded = replied.saga().handle(new RefundDone(), POLICY);

        assertThat(refunded.saga().state()).isEqualTo(new Completed());
        assertThat(refunded.effects()).containsExactly(new SagaEffect.PublishCompleted(eur("100"), eur("50")));
    }

    @Test
    void aRejectionRefundsTheWholeAmountAndEndsRefunded() {
        Transition replied = awaiting().handle(new LoanRejected(command, RejectionReason.NOT_FOUND), POLICY);

        assertThat(replied.saga().state()).isEqualTo(new RefundPending(RefundCause.REJECTED));
        assertThat(replied.effects()).containsExactly(new SagaEffect.RequestRefund(AMOUNT, RefundCause.REJECTED));

        Transition refunded = replied.saga().handle(new RefundDone(), POLICY);

        assertThat(refunded.saga().state()).isEqualTo(new Refunded());
        assertThat(refunded.effects()).containsExactly(new SagaEffect.PublishRefunded(AMOUNT, RejectionReason.NOT_FOUND));
    }

    // ---- timeouts ------------------------------------------------------------------------------------------

    @Test
    void aTimeoutResendsTheSameCommandThreeTimesAndThenFails() {
        PaymentAllocationSaga saga = awaiting();
        Instant now = T0;

        for (int resend = 1; resend <= 3; resend++) {
            now = now.plus(POLICY.timeout());
            Transition transition = saga.handle(new TimerFired(now), POLICY);
            assertThat(transition.effects()).containsExactly(new SagaEffect.SendCommand());
            saga = transition.saga();
            assertThat(saga.attempts()).isEqualTo(resend);
            assertThat(saga.commandId()).as("a resend keeps the command id").isEqualTo(command);
            assertThat(saga.state()).isEqualTo(new AwaitingLoan());
            assertThat(saga.deadline()).isEqualTo(now.plus(POLICY.timeout()));
        }

        Transition giveUp = saga.handle(new TimerFired(now.plus(POLICY.timeout())), POLICY);

        assertThat(giveUp.saga().state()).isEqualTo(new Failed());
        assertThat(giveUp.saga().failure()).contains("3 resend");
        assertThat(giveUp.saga().deadline()).isNull();
        assertThat(giveUp.effects()).singleElement().isInstanceOf(SagaEffect.GiveUp.class);
    }

    @Test
    void aTimerBeforeTheDeadlineDoesNothing() {
        PaymentAllocationSaga saga = awaiting();

        Transition early = saga.handle(new TimerFired(T0.plus(POLICY.timeout()).minusSeconds(1)), POLICY);

        assertThat(early.changed()).isFalse();
        assertThat(early.effects()).isEmpty();
    }

    // ---- duplicate, late and foreign replies ---------------------------------------------------------------

    @Test
    void aDuplicateReplyIsIgnored() {
        PaymentAllocationSaga afterFirst = awaiting().handle(appliedWithExcess(), POLICY).saga();

        Transition duplicate = afterFirst.handle(appliedWithExcess(), POLICY);

        assertThat(duplicate.changed()).isFalse();
        assertThat(duplicate.saga()).isEqualTo(afterFirst);
        assertThat(duplicate.effects()).isEmpty();
    }

    @Test
    void aRejectionAfterAnApplicationIsIgnoredAndTheOtherWayAround() {
        PaymentAllocationSaga completed = awaiting().handle(appliedInFull(), POLICY).saga();
        assertThat(completed.handle(rejected(), POLICY).changed()).isFalse();

        PaymentAllocationSaga refunding = awaiting().handle(rejected(), POLICY).saga();
        assertThat(refunding.handle(appliedInFull(), POLICY).changed()).isFalse();
        assertThat(refunding.state()).isEqualTo(new RefundPending(RefundCause.REJECTED));
    }

    @Test
    void aReplyForAnotherCommandIsIgnoredInEveryStateThatListens() {
        CommandId other = CommandId.newId();
        List<SagaInput> foreign = List.of(new LoanApplied(other, AMOUNT, Money.zero(EUR)),
            new LoanRejected(other, RejectionReason.LOAN_CLOSED));

        for (PaymentAllocationSaga saga : List.of(awaiting(), failed())) {
            for (SagaInput input : foreign) {
                assertThat(saga.handle(input, POLICY).changed()).as("%s %s", saga.state(), input).isFalse();
            }
        }
    }

    @Test
    void aLateReplyAfterFailedIsHonoured() {
        PaymentAllocationSaga failed = failed();

        Transition late = failed.handle(appliedWithExcess(), POLICY);

        assertThat(late.saga().state()).isEqualTo(new RefundPending(RefundCause.EXCESS));
        assertThat(late.effects()).containsExactly(new SagaEffect.RequestRefund(eur("50"), RefundCause.EXCESS));
        assertThat(late.saga().failure()).as("the failure stays on record").isNotNull();
    }

    @Test
    void aTimerAfterFailedDoesNotResendAgain() {
        Transition transition = failed().handle(new TimerFired(T0.plus(Duration.ofDays(1))), POLICY);

        assertThat(transition.changed()).isFalse();
    }

    // ---- persistence helpers -------------------------------------------------------------------------------

    @Test
    void stateRoundTripsThroughItsStoredColumns() {
        for (SagaState state : List.of(new Received(), new AwaitingLoan(), new Applied(),
            new RefundPending(RefundCause.EXCESS), new RefundPending(RefundCause.REJECTED), new Completed(),
            new Refunded(), new Failed())) {
            assertThat(SagaState.of(state.code(), state.step())).isEqualTo(state);
        }
    }

    @Test
    void theVersionIsCarriedThroughTransitions() {
        PaymentAllocationSaga loaded = fresh.withVersion(7);

        assertThat(loaded.handle(new Start(T0), POLICY).saga().version()).isEqualTo(7);
    }
}
