package dev.architecturelearner.loanservicing.payments.domain.saga;

import dev.architecturelearner.loanservicing.payments.domain.model.Money;
import dev.architecturelearner.loanservicing.payments.domain.model.RejectionReason;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaAction.PublishPaymentCompleted;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaAction.PublishPaymentRefunded;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaAction.RaiseFailureAlert;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaAction.RequestRefund;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaAction.SendApplyPaymentCommand;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaInput.LoanApplied;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaInput.LoanRejected;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaInput.RefundIssued;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaInput.Start;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaInput.TimedOut;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaState.Applied;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaState.AwaitingLoan;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaState.Completed;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaState.Failed;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaState.Received;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaState.RefundPending;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaState.Refunded;
import org.junit.jupiter.api.Test;
import org.junit.jupiter.params.ParameterizedTest;
import org.junit.jupiter.params.provider.EnumSource;
import org.junit.jupiter.params.provider.MethodSource;

import java.math.BigDecimal;
import java.time.Duration;
import java.time.Instant;
import java.util.Currency;
import java.util.List;
import java.util.UUID;
import java.util.stream.Stream;

import static org.assertj.core.api.Assertions.assertThat;

/** ADR-0023: every state against every input, then the paths and the duplicate, late and stale cases one by one. */
class PaymentAllocationSagaTest {

    static final Currency EUR = Currency.getInstance("EUR");
    static final Instant START = Instant.parse("2026-03-01T10:00:00Z");
    static final SagaPolicy POLICY = new SagaPolicy(Duration.ofMinutes(5), 3);
    static final UUID SAGA = UUID.fromString("0190a1b2-0000-7000-8000-0000000000a1");
    static final UUID PAYMENT = UUID.fromString("0190a1b2-0000-7000-8000-0000000000b1");
    static final UUID LOAN = UUID.fromString("0190a1b2-0000-7000-8000-0000000000c1");
    static final UUID COMMAND = UUID.fromString("0190a1b2-0000-7000-8000-0000000000d1");
    static final UUID REFUND = PaymentAllocationSaga.refundIdOf(SAGA);

    static Money eur(String amount) {
        return new Money(new BigDecimal(amount), EUR);
    }

    static PaymentAllocationSaga saga(SagaState state) {
        return PaymentAllocationSaga.reconstitute(SAGA, PAYMENT, LOAN, eur("100.00"), state, 3);
    }

    static AwaitingLoan awaiting(int attempts) {
        return new AwaitingLoan(COMMAND, attempts, START.plus(POLICY.timeout()));
    }

    /** Past every deadline, so TimedOut is due. */
    static final Instant LATER = START.plus(Duration.ofMinutes(10));

    // ---- the matrix ---------------------------------------------------------------------------------------------

    record Case(String name, SagaState from, SagaInput input, String expectedState, List<Class<?>> expectedActions) {
        @Override
        public String toString() {
            return name;
        }
    }

    private static Case change(SagaState from, SagaInput input, String to, Class<?>... actions) {
        return new Case(from.stateName() + " + " + input.getClass().getSimpleName() + " -> " + to, from, input, to,
                List.of(actions));
    }

    private static Case ignored(SagaState from, SagaInput input) {
        return new Case(from.stateName() + " + " + input.getClass().getSimpleName() + " ignored", from, input,
                from.stateName(), List.of());
    }

    static Stream<Case> matrix() {
        SagaState received = new Received();
        SagaState waiting = awaiting(1);
        SagaState applied = new Applied(eur("100.00"), eur("0.00"));
        SagaState refundPending = new RefundPending(REFUND, eur("20.00"), eur("80.00"), null);
        SagaState completed = new Completed(eur("100.00"), eur("0.00"));
        SagaState refunded = new Refunded(eur("100.00"), RejectionReason.LOAN_CLOSED);
        SagaState failed = new Failed("gave up");

        SagaInput start = new Start(COMMAND);
        SagaInput loanApplied = new LoanApplied(COMMAND, eur("100.00"), eur("0.00"));
        SagaInput loanRejected = new LoanRejected(COMMAND, RejectionReason.NOT_FOUND);
        SagaInput refundIssued = new RefundIssued(REFUND);
        SagaInput timedOut = new TimedOut();

        return Stream.of(
                // Received: only Start does anything.
                change(received, start, "AWAITING_LOAN", SendApplyPaymentCommand.class),
                ignored(received, loanApplied), ignored(received, loanRejected), ignored(received, refundIssued),
                ignored(received, timedOut),
                // AwaitingLoan: the reply or the timeout moves it on.
                ignored(waiting, start),
                change(waiting, loanApplied, "COMPLETED", PublishPaymentCompleted.class),
                change(waiting, loanRejected, "REFUND_PENDING", RequestRefund.class),
                ignored(waiting, refundIssued),
                change(waiting, timedOut, "AWAITING_LOAN", SendApplyPaymentCommand.class),
                // Applied is transient: whatever arrives, it settles.
                change(applied, start, "COMPLETED", PublishPaymentCompleted.class),
                change(applied, loanApplied, "COMPLETED", PublishPaymentCompleted.class),
                change(applied, loanRejected, "COMPLETED", PublishPaymentCompleted.class),
                change(applied, refundIssued, "COMPLETED", PublishPaymentCompleted.class),
                change(applied, timedOut, "COMPLETED", PublishPaymentCompleted.class),
                // RefundPending: only its own refund finishes it.
                ignored(refundPending, start), ignored(refundPending, loanApplied),
                ignored(refundPending, loanRejected),
                change(refundPending, refundIssued, "COMPLETED", PublishPaymentCompleted.class),
                ignored(refundPending, timedOut),
                // The end states ignore everything: duplicates and late messages change nothing.
                ignored(completed, start), ignored(completed, loanApplied), ignored(completed, loanRejected),
                ignored(completed, refundIssued), ignored(completed, timedOut),
                ignored(refunded, start), ignored(refunded, loanApplied), ignored(refunded, loanRejected),
                ignored(refunded, refundIssued), ignored(refunded, timedOut),
                ignored(failed, start), ignored(failed, loanApplied), ignored(failed, loanRejected),
                ignored(failed, refundIssued), ignored(failed, timedOut));
    }

    @ParameterizedTest(name = "{0}")
    @MethodSource("matrix")
    void everyStateAgainstEveryInput(Case c) {
        PaymentAllocationSaga saga = saga(c.from());

        Transition transition = saga.handle(c.input(), LATER, POLICY);

        assertThat(saga.state().stateName()).isEqualTo(c.expectedState());
        assertThat(transition.changed()).isEqualTo(!c.expectedActions().isEmpty());
        assertThat(transition.actions()).extracting(Object::getClass)
                .containsExactlyElementsOf((List) c.expectedActions());
    }

    @Test
    void theMatrixCoversEveryStateAndEveryInput() {
        List<Case> cases = matrix().toList();
        assertThat(cases).hasSize(7 * 5);
        assertThat(cases.stream().map(c -> c.from().stateName()).distinct()).hasSize(7);
        assertThat(cases.stream().map(c -> c.input().getClass()).distinct()).hasSize(5);
    }

    // ---- paths --------------------------------------------------------------------------------------------------

    @Test
    void startSendsTheCommandAndSetsTheDeadline() {
        PaymentAllocationSaga saga = PaymentAllocationSaga.start(PAYMENT, LOAN, eur("100.00"));

        Transition transition = saga.handle(new Start(COMMAND), START, POLICY);

        assertThat(saga.state()).isEqualTo(new AwaitingLoan(COMMAND, 1, START.plus(Duration.ofMinutes(5))));
        assertThat(transition.actions()).containsExactly(new SendApplyPaymentCommand(COMMAND, 1));
        assertThat(saga.version()).isZero();
    }

    @Test
    void aFullApplicationCompletesAndPublishesPaymentCompleted() {
        PaymentAllocationSaga saga = saga(awaiting(1));

        Transition transition = saga.handle(new LoanApplied(COMMAND, eur("100.00"), eur("0.00")), START, POLICY);

        assertThat(saga.state()).isEqualTo(new Completed(eur("100.00"), eur("0.00")));
        assertThat(transition.actions()).containsExactly(new PublishPaymentCompleted(eur("100.00"), eur("0.00")));
    }

    @Test
    void anOverpaymentRefundsTheExcessAndCompletesWhenTheRefundIsIssued() {
        PaymentAllocationSaga saga = saga(awaiting(1));

        Transition applied = saga.handle(new LoanApplied(COMMAND, eur("80.00"), eur("20.00")), START, POLICY);

        assertThat(saga.state()).isEqualTo(new RefundPending(REFUND, eur("20.00"), eur("80.00"), null));
        assertThat(applied.actions()).containsExactly(new RequestRefund(REFUND, eur("20.00")));

        Transition issued = saga.handle(new RefundIssued(REFUND), START, POLICY);

        assertThat(saga.state()).isEqualTo(new Completed(eur("80.00"), eur("20.00")));
        assertThat(issued.actions()).containsExactly(new PublishPaymentCompleted(eur("80.00"), eur("20.00")));
    }

    @ParameterizedTest
    @EnumSource(RejectionReason.class)
    void aRejectionRefundsTheWholeAmountAndEndsRefunded(RejectionReason reason) {
        PaymentAllocationSaga saga = saga(awaiting(1));

        Transition rejected = saga.handle(new LoanRejected(COMMAND, reason), START, POLICY);

        assertThat(saga.state()).isEqualTo(new RefundPending(REFUND, eur("100.00"), eur("0.00"), reason));
        assertThat(rejected.actions()).containsExactly(new RequestRefund(REFUND, eur("100.00")));

        Transition issued = saga.handle(new RefundIssued(REFUND), START, POLICY);

        assertThat(saga.state()).isEqualTo(new Refunded(eur("100.00"), reason));
        assertThat(issued.actions()).containsExactly(new PublishPaymentRefunded(eur("100.00"), reason));
    }

    @Test
    void theRefundIdFollowsFromTheSagaIdSoARepeatedRequestIsTheSameRefund() {
        assertThat(PaymentAllocationSaga.refundIdOf(SAGA)).isEqualTo(PaymentAllocationSaga.refundIdOf(SAGA));
        assertThat(PaymentAllocationSaga.refundIdOf(SAGA)).isNotEqualTo(PaymentAllocationSaga.refundIdOf(UUID.randomUUID()));
    }

    // ---- duplicate, late and stale messages ---------------------------------------------------------------------

    @Test
    void aDuplicateReplyAfterCompletionChangesNothing() {
        PaymentAllocationSaga saga = saga(awaiting(1));
        LoanApplied reply = new LoanApplied(COMMAND, eur("100.00"), eur("0.00"));
        saga.handle(reply, START, POLICY);
        SagaState done = saga.state();

        Transition duplicate = saga.handle(reply, START, POLICY);

        assertThat(duplicate).isEqualTo(Transition.ignored());
        assertThat(saga.state()).isSameAs(done);
    }

    @Test
    void aDuplicateReplyWhileTheRefundIsPendingChangesNothing() {
        PaymentAllocationSaga saga = saga(awaiting(1));
        LoanApplied reply = new LoanApplied(COMMAND, eur("80.00"), eur("20.00"));
        saga.handle(reply, START, POLICY);
        SagaState pending = saga.state();

        assertThat(saga.handle(reply, START, POLICY)).isEqualTo(Transition.ignored());
        assertThat(saga.handle(new LoanRejected(COMMAND, RejectionReason.LOAN_CLOSED), START, POLICY))
                .isEqualTo(Transition.ignored());
        assertThat(saga.state()).isSameAs(pending);
    }

    @Test
    void aLateReplyAfterTheSagaFailedIsIgnored() {
        PaymentAllocationSaga saga = saga(awaiting(4));
        saga.handle(new TimedOut(), LATER, POLICY);
        assertThat(saga.state()).isInstanceOf(Failed.class);

        Transition late = saga.handle(new LoanApplied(COMMAND, eur("100.00"), eur("0.00")), LATER, POLICY);

        assertThat(late).isEqualTo(Transition.ignored());
        assertThat(saga.state()).isInstanceOf(Failed.class);
    }

    @Test
    void aReplyToAnotherCommandIsIgnored() {
        PaymentAllocationSaga saga = saga(awaiting(2));
        UUID other = UUID.randomUUID();

        assertThat(saga.handle(new LoanApplied(other, eur("100.00"), eur("0.00")), START, POLICY))
                .isEqualTo(Transition.ignored());
        assertThat(saga.handle(new LoanRejected(other, RejectionReason.NOT_FOUND), START, POLICY))
                .isEqualTo(Transition.ignored());
        assertThat(saga.state()).isEqualTo(awaiting(2));
    }

    @Test
    void aRefundIssuedForAnotherRefundIsIgnored() {
        PaymentAllocationSaga saga = saga(new RefundPending(REFUND, eur("20.00"), eur("80.00"), null));

        assertThat(saga.handle(new RefundIssued(UUID.randomUUID()), START, POLICY)).isEqualTo(Transition.ignored());
        assertThat(saga.state()).isInstanceOf(RefundPending.class);
    }

    @Test
    void aReplyThatDoesNotAddUpToThePaymentFailsTheSagaWithAnAlert() {
        PaymentAllocationSaga saga = saga(awaiting(1));

        Transition transition = saga.handle(new LoanApplied(COMMAND, eur("60.00"), eur("20.00")), START, POLICY);

        assertThat(saga.state()).isInstanceOf(Failed.class);
        assertThat(transition.actions()).singleElement().isInstanceOf(RaiseFailureAlert.class);
    }

    // ---- timeout and resend -------------------------------------------------------------------------------------

    @Test
    void aTimeoutBeforeTheDeadlineIsIgnored() {
        PaymentAllocationSaga saga = saga(awaiting(1));

        Transition early = saga.handle(new TimedOut(), START.plus(Duration.ofMinutes(4)), POLICY);

        assertThat(early).isEqualTo(Transition.ignored());
        assertThat(saga.state()).isEqualTo(awaiting(1));
    }

    @Test
    void eachTimeoutResendsTheSameCommandUntilTheResendsAreUsedUpThenTheSagaFails() {
        PaymentAllocationSaga saga = saga(awaiting(1));
        Instant now = START;

        for (int attempt = 2; attempt <= 4; attempt++) {
            now = now.plus(Duration.ofMinutes(5));
            Transition resend = saga.handle(new TimedOut(), now, POLICY);
            assertThat(resend.actions()).containsExactly(new SendApplyPaymentCommand(COMMAND, attempt));
            assertThat(saga.state()).isEqualTo(new AwaitingLoan(COMMAND, attempt, now.plus(Duration.ofMinutes(5))));
        }

        now = now.plus(Duration.ofMinutes(5));
        Transition last = saga.handle(new TimedOut(), now, POLICY);

        assertThat(saga.state()).isInstanceOf(Failed.class);
        assertThat(last.actions()).singleElement().isInstanceOf(RaiseFailureAlert.class);
    }

    @Test
    void aReplyAfterAResendStillCompletesTheSaga() {
        PaymentAllocationSaga saga = saga(awaiting(1));
        saga.handle(new TimedOut(), LATER, POLICY);

        saga.handle(new LoanApplied(COMMAND, eur("100.00"), eur("0.00")), LATER, POLICY);

        assertThat(saga.state()).isInstanceOf(Completed.class);
    }

    @Test
    void withNoResendsAllowedTheFirstTimeoutFails() {
        PaymentAllocationSaga saga = saga(awaiting(1));

        saga.handle(new TimedOut(), LATER, new SagaPolicy(Duration.ofMinutes(5), 0));

        assertThat(saga.state()).isInstanceOf(Failed.class);
    }

    @Test
    void policyRejectsNonsense() {
        org.junit.jupiter.api.Assertions.assertThrows(IllegalArgumentException.class,
                () -> new SagaPolicy(Duration.ZERO, 3));
        org.junit.jupiter.api.Assertions.assertThrows(IllegalArgumentException.class,
                () -> new SagaPolicy(Duration.ofMinutes(1), -1));
    }

    @Test
    void everyStateHasAStoredNameAndAStep() {
        List<SagaState> states = List.of(new Received(), awaiting(1), new Applied(eur("1.00"), eur("0.00")),
                new RefundPending(REFUND, eur("1.00"), eur("0.00"), RejectionReason.NOT_FOUND),
                new Completed(eur("1.00"), eur("0.00")), new Refunded(eur("1.00"), RejectionReason.NOT_FOUND),
                new Failed("x"));
        assertThat(states).extracting(SagaState::stateName).containsExactly("RECEIVED", "AWAITING_LOAN", "APPLIED",
                "REFUND_PENDING", "COMPLETED", "REFUNDED", "FAILED");
        assertThat(states).extracting(SagaState::step).doesNotContainNull();
    }
}
