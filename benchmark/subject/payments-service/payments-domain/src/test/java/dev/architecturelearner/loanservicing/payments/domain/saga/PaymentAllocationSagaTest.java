package dev.architecturelearner.loanservicing.payments.domain.saga;

import dev.architecturelearner.loanservicing.payments.domain.model.RefundReason;
import dev.architecturelearner.loanservicing.payments.domain.model.Money;
import dev.architecturelearner.loanservicing.payments.domain.model.RejectionReason;
import dev.architecturelearner.loanservicing.payments.domain.model.SagaId;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaEffect.Ignored;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaEffect.PublishCompleted;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaEffect.PublishRefunded;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaEffect.RaiseAlert;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaEffect.RecordApplication;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaEffect.RecordRejection;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaEffect.RequestRefund;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaEffect.SendApplyCommand;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaInput.LoanApplied;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaInput.LoanRejected;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaInput.RefundFailed;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaInput.RefundSucceeded;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaInput.Settle;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaInput.Start;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaInput.Timeout;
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
import org.junit.jupiter.params.provider.ValueSource;

import java.math.BigDecimal;
import java.time.Duration;
import java.util.ArrayList;
import java.util.Currency;
import java.util.List;
import java.util.Set;

import static org.assertj.core.api.Assertions.assertThat;

/** The table of ADR-0023: one test per row, then every other state and input pair must change nothing. */
class PaymentAllocationSagaTest {

    private static final Currency EUR = Currency.getInstance("EUR");

    private static Money eur(String amount) {
        return new Money(new BigDecimal(amount), EUR);
    }

    private static final LoanApplied FULL = new LoanApplied(eur("100.00"), eur("0.00"));
    private static final LoanApplied OVERPAID = new LoanApplied(eur("80.00"), eur("20.00"));
    private static final LoanRejected REJECTED = new LoanRejected(RejectionReason.LOAN_CLOSED);

    // ---- Received ----

    @Test
    void receivedStartsAndSendsTheCommand() {
        Transition t = PaymentAllocationSaga.handle(new Received(), new Start());

        assertThat(t.next()).isEqualTo(new AwaitingLoan(0));
        assertThat(t.effects()).containsExactly(new SendApplyCommand());
    }

    // ---- AwaitingLoan ----

    @Test
    void appliedWithoutExcessCompletes() {
        Transition t = PaymentAllocationSaga.handle(new AwaitingLoan(0), FULL);

        assertThat(t.next()).isEqualTo(new Completed());
        assertThat(t.effects()).containsExactly(new RecordApplication(eur("100.00"), eur("0.00")),
                new PublishCompleted());
    }

    @Test
    void appliedWithExcessWaitsForTheRefundOfTheExcess() {
        Transition t = PaymentAllocationSaga.handle(new AwaitingLoan(0), OVERPAID);

        assertThat(t.next()).isEqualTo(new RefundPending(RefundReason.EXCESS, 0));
        assertThat(t.effects()).containsExactly(new RecordApplication(eur("80.00"), eur("20.00")),
                new RequestRefund(RefundReason.EXCESS));
    }

    @ParameterizedTest
    @EnumSource(RejectionReason.class)
    void rejectedRefundsTheWholeAmount(RejectionReason reason) {
        Transition t = PaymentAllocationSaga.handle(new AwaitingLoan(1), new LoanRejected(reason));

        assertThat(t.next()).isEqualTo(new RefundPending(RefundReason.REJECTED, 0));
        assertThat(t.effects()).containsExactly(new RecordRejection(reason), new RequestRefund(RefundReason.REJECTED));
    }

    @ParameterizedTest
    @ValueSource(ints = {0, 1, 2})
    void aTimeoutResendsUpToThreeTimes(int resends) {
        Transition t = PaymentAllocationSaga.handle(new AwaitingLoan(resends), new Timeout());

        assertThat(t.next()).isEqualTo(new AwaitingLoan(resends + 1));
        assertThat(t.effects()).containsExactly(new SendApplyCommand());
    }

    @Test
    void theTimeoutAfterTheThirdResendFailsTheSagaAndAlerts() {
        Transition t = PaymentAllocationSaga.handle(new AwaitingLoan(3), new Timeout());

        assertThat(t.next()).isEqualTo(new Failed(Step.APPLY_TO_LOAN));
        assertThat(t.effects()).singleElement().isInstanceOfSatisfying(RaiseAlert.class,
                alert -> assertThat(alert.step()).isEqualTo(Step.APPLY_TO_LOAN));
    }

    // ---- Applied (a state the saga only passes through) ----

    @Test
    void appliedSettlesByItself() {
        assertThat(PaymentAllocationSaga.handle(new Applied(eur("5.00"), eur("0.00")), new Settle()).next())
                .isEqualTo(new Completed());
        assertThat(PaymentAllocationSaga.handle(new Applied(eur("5.00"), eur("1.00")), new Settle()).next())
                .isEqualTo(new RefundPending(RefundReason.EXCESS, 0));
    }

    // ---- RefundPending ----

    @Test
    void anExcessRefundThatSucceedsCompletes() {
        Transition t = PaymentAllocationSaga.handle(new RefundPending(RefundReason.EXCESS, 1), new RefundSucceeded());

        assertThat(t.next()).isEqualTo(new Completed());
        assertThat(t.effects()).containsExactly(new PublishCompleted());
    }

    @Test
    void aFullRefundThatSucceedsEndsRefunded() {
        Transition t = PaymentAllocationSaga.handle(new RefundPending(RefundReason.REJECTED, 0),
                new RefundSucceeded());

        assertThat(t.next()).isEqualTo(new Refunded());
        assertThat(t.effects()).containsExactly(new PublishRefunded());
    }

    @ParameterizedTest
    @EnumSource(RefundReason.class)
    void aFailedRefundIsRetriedThreeTimes(RefundReason reason) {
        for (int failures = 0; failures < 3; failures++) {
            Transition t = PaymentAllocationSaga.handle(new RefundPending(reason, failures), new RefundFailed());

            assertThat(t.next()).isEqualTo(new RefundPending(reason, failures + 1));
            assertThat(t.effects()).isEmpty();
        }
    }

    @Test
    void theFourthFailedRefundFailsTheSagaAndAlerts() {
        Transition excess = PaymentAllocationSaga.handle(new RefundPending(RefundReason.EXCESS, 3), new RefundFailed());
        Transition full = PaymentAllocationSaga.handle(new RefundPending(RefundReason.REJECTED, 3), new RefundFailed());

        assertThat(excess.next()).isEqualTo(new Failed(Step.REFUND_EXCESS));
        assertThat(full.next()).isEqualTo(new Failed(Step.REFUND_FULL));
        assertThat(excess.effects()).singleElement().isInstanceOf(RaiseAlert.class);
        assertThat(full.effects()).singleElement().isInstanceOf(RaiseAlert.class);
    }

    // ---- every other pair: a duplicate or late input changes nothing and is logged ----

    private static final List<SagaState> STATES = List.of(new Received(), new AwaitingLoan(0), new AwaitingLoan(3),
            new Applied(eur("1.00"), eur("0.00")), new RefundPending(RefundReason.EXCESS, 0),
            new RefundPending(RefundReason.REJECTED, 3), new Completed(), new Refunded(),
            new Failed(Step.APPLY_TO_LOAN), new Failed(Step.REFUND_FULL));

    private static final List<SagaInput> INPUTS = List.of(new Start(), FULL, OVERPAID, REJECTED, new Timeout(),
            new RefundSucceeded(), new RefundFailed(), new Settle());

    /** The pairs above and nothing else. */
    private static boolean handled(SagaState state, SagaInput input) {
        return switch (state) {
            case Received r -> input instanceof Start;
            case AwaitingLoan a -> input instanceof LoanApplied || input instanceof LoanRejected
                    || input instanceof Timeout;
            case Applied a -> input instanceof Settle;
            case RefundPending p -> input instanceof RefundSucceeded || input instanceof RefundFailed;
            case Completed c -> false;
            case Refunded r -> false;
            case Failed f -> false;
        };
    }

    @Test
    void everyOtherStateAndInputPairIsIgnoredAndLogged() {
        List<String> wrong = new ArrayList<>();
        int checked = 0;
        for (SagaState state : STATES) {
            for (SagaInput input : INPUTS) {
                if (handled(state, input)) {
                    continue;
                }
                checked++;
                Transition t = PaymentAllocationSaga.handle(state, input);
                if (!t.next().equals(state) || !t.isIgnored() || t.effects().size() != 1
                        || !(t.effects().get(0) instanceof Ignored)) {
                    wrong.add(state + " + " + input + " -> " + t);
                }
            }
        }
        assertThat(wrong).isEmpty();
        assertThat(checked).isGreaterThan(50);
    }

    @Test
    void aDuplicateReplyAfterCompletionChangesNothing() {
        SagaState state = PaymentAllocationSaga.handle(new AwaitingLoan(0), OVERPAID).next();
        SagaState done = PaymentAllocationSaga.handle(state, new RefundSucceeded()).next();

        Transition duplicate = PaymentAllocationSaga.handle(done, OVERPAID);

        assertThat(done).isEqualTo(new Completed());
        assertThat(duplicate.next()).isEqualTo(done);
        assertThat(duplicate.isIgnored()).isTrue();
    }

    @Test
    void aLateReplyAfterFailureDoesNotReopenTheSaga() {
        SagaState failed = PaymentAllocationSaga.handle(new AwaitingLoan(3), new Timeout()).next();

        Transition late = PaymentAllocationSaga.handle(failed, FULL);

        assertThat(late.next()).isEqualTo(new Failed(Step.APPLY_TO_LOAN));
        assertThat(late.isIgnored()).isTrue();
    }

    @Test
    void aDuplicateRejectionWhileTheRefundIsPendingIsIgnored() {
        SagaState pending = PaymentAllocationSaga.handle(new AwaitingLoan(0), REJECTED).next();

        Transition duplicate = PaymentAllocationSaga.handle(pending, REJECTED);

        assertThat(duplicate.next()).isEqualTo(pending);
        assertThat(duplicate.isIgnored()).isTrue();
    }

    // ---- what is stored ----

    @Test
    void theStoredColumnsRestoreTheState() {
        List<SagaState> storable = List.of(new Received(), new AwaitingLoan(2), new RefundPending(RefundReason.EXCESS, 1),
                new RefundPending(RefundReason.REJECTED, 0), new Completed(), new Refunded(),
                new Failed(Step.APPLY_TO_LOAN), new Failed(Step.REFUND_EXCESS), new Failed(Step.REFUND_FULL));
        for (SagaState state : storable) {
            SagaState restored = PaymentAllocationSaga.restore(PaymentAllocationSaga.nameOf(state),
                    PaymentAllocationSaga.stepOf(state).name(), PaymentAllocationSaga.attemptsOf(state));
            assertThat(restored).isEqualTo(state);
        }
    }

    @Test
    void theCommandIdDependsOnlyOnTheSagaAndTheStep() {
        SagaId saga = SagaId.newId();

        assertThat(PaymentAllocationSaga.commandId(saga, Step.APPLY_TO_LOAN))
                .isEqualTo(PaymentAllocationSaga.commandId(saga, Step.APPLY_TO_LOAN))
                .isNotEqualTo(PaymentAllocationSaga.commandId(saga, Step.REFUND_FULL))
                .isNotEqualTo(PaymentAllocationSaga.commandId(SagaId.newId(), Step.APPLY_TO_LOAN));
    }

    @Test
    void deadlinesFollowTheState() {
        assertThat(PaymentAllocationSaga.dueIn(new AwaitingLoan(0))).isEqualTo(Duration.ofMinutes(5));
        assertThat(PaymentAllocationSaga.dueIn(new RefundPending(RefundReason.EXCESS, 0))).isEqualTo(Duration.ZERO);
        assertThat(PaymentAllocationSaga.dueIn(new RefundPending(RefundReason.EXCESS, 2)))
                .isEqualTo(Duration.ofSeconds(60));
        assertThat(PaymentAllocationSaga.dueIn(new Completed())).isNull();
        assertThat(PaymentAllocationSaga.dueIn(new Failed(Step.APPLY_TO_LOAN))).isNull();
    }
}
