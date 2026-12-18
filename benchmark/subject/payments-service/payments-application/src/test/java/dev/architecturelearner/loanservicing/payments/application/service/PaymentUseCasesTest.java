package dev.architecturelearner.loanservicing.payments.application.service;

import dev.architecturelearner.loanservicing.payments.application.port.in.GetPayment.Status;
import dev.architecturelearner.loanservicing.payments.application.port.in.HandleLoanReply;
import dev.architecturelearner.loanservicing.payments.application.port.in.ReceivePayment;
import dev.architecturelearner.loanservicing.payments.application.port.out.PaymentMessagePublisher.ApplyPaymentToLoan;
import dev.architecturelearner.loanservicing.payments.application.port.out.PaymentMessagePublisher.PaymentCompleted;
import dev.architecturelearner.loanservicing.payments.application.port.out.PaymentMessagePublisher.PaymentRefunded;
import dev.architecturelearner.loanservicing.payments.application.port.out.PaymentMessagePublisher.RefundRequested;
import dev.architecturelearner.loanservicing.payments.domain.error.InvalidPayment;
import dev.architecturelearner.loanservicing.payments.domain.error.PaymentNotFound;
import dev.architecturelearner.loanservicing.payments.domain.model.PaymentId;
import dev.architecturelearner.loanservicing.payments.domain.model.Refund;
import dev.architecturelearner.loanservicing.payments.domain.model.RefundReason;
import dev.architecturelearner.loanservicing.payments.domain.model.RejectionReason;
import dev.architecturelearner.loanservicing.payments.domain.model.Saga;
import dev.architecturelearner.loanservicing.payments.domain.model.SagaId;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaState;
import dev.architecturelearner.loanservicing.payments.domain.saga.Step;
import org.junit.jupiter.api.Test;

import java.time.Duration;
import java.time.LocalDate;
import java.util.UUID;

import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

/** The three paths of ADR-0023 (applied, overpaid, rejected) and what the duplicate and late messages do. */
class PaymentUseCasesTest extends UseCaseTest {

    // ---- receiving ----

    @Test
    void receivingStoresThePaymentStartsTheSagaAndSendsTheCommand() {
        var view = receive("100.00");

        assertThat(view.status()).isEqualTo(Status.AWAITING_LOAN);
        Saga saga = sagas.only();
        assertThat(saga.state()).isEqualTo(new SagaState.AwaitingLoan(0));
        assertThat(saga.deadline()).isEqualTo(clock.instant().plus(Duration.ofMinutes(5)));
        assertThat(payments.rows).containsKey(view.payment().id());
        ApplyPaymentToLoan command = publisher.ofType(ApplyPaymentToLoan.class).get(0);
        assertThat(command.commandId()).isEqualTo(commandOf(saga));
        assertThat(command.sagaId()).isEqualTo(saga.id());
        assertThat(command.amount()).isEqualTo(eur("100.00"));
        assertThat(command.loanId()).isEqualTo(LOAN);
    }

    @Test
    void aMissingReceivedOnMeansTodayInUtc() {
        var view = receive.execute(new ReceivePayment.Command(LOAN, eur("5.00"), null));

        assertThat(view.payment().receivedOn()).isEqualTo(LocalDate.of(2030, 1, 10));
    }

    @Test
    void aPaymentOfZeroIsRefusedAndStartsNothing() {
        assertThatThrownBy(() -> receive("0.00")).isInstanceOf(InvalidPayment.class);

        assertThat(sagas.rows).isEmpty();
        assertThat(publisher.messages).isEmpty();
    }

    // ---- path 1: applied in full ----

    @Test
    void aPaymentAppliedInFullCompletes() {
        var view = receive("100.00");
        Saga saga = sagas.only();

        replies.handle(applied(saga, "100.00", "0.00"));

        assertThat(sagas.only().state()).isEqualTo(new SagaState.Completed());
        assertThat(sagas.only().deadline()).isNull();
        assertThat(get.execute(view.payment().id()).status()).isEqualTo(Status.COMPLETED);
        PaymentCompleted completed = publisher.ofType(PaymentCompleted.class).get(0);
        assertThat(completed.applied()).isEqualTo(eur("100.00"));
        assertThat(completed.refunded()).isEqualTo(eur("0.00"));
        assertThat(publisher.ofType(RefundRequested.class)).isEmpty();
    }

    // ---- path 2: overpayment ----

    @Test
    void anOverpaymentRefundsTheExcessThenCompletes() {
        var view = receive("100.00");
        Saga saga = sagas.only();

        replies.handle(applied(saga, "80.00", "20.00"));

        assertThat(sagas.only().state()).isEqualTo(new SagaState.RefundPending(RefundReason.EXCESS, 0));
        assertThat(get.execute(view.payment().id()).status()).isEqualTo(Status.REFUND_PENDING);
        RefundRequested requested = publisher.ofType(RefundRequested.class).get(0);
        assertThat(requested.amount()).isEqualTo(eur("20.00"));
        assertThat(requested.reason()).isEqualTo(RefundReason.EXCESS);
        assertThat(publisher.ofType(PaymentCompleted.class)).isEmpty();

        assertThat(refundWorker.process()).isEqualTo(1);

        assertThat(sagas.only().state()).isEqualTo(new SagaState.Completed());
        assertThat(gateway.attempts).singleElement().satisfies(r -> assertThat(r.amount()).isEqualTo(eur("20.00")));
        assertThat(refunds.rows.get(view.payment().id()).status()).isEqualTo(Refund.Status.SUCCEEDED);
        PaymentCompleted completed = publisher.ofType(PaymentCompleted.class).get(0);
        assertThat(completed.applied()).isEqualTo(eur("80.00"));
        assertThat(completed.refunded()).isEqualTo(eur("20.00"));
        var done = get.execute(view.payment().id());
        assertThat(done.status()).isEqualTo(Status.COMPLETED);
        assertThat(done.refunded()).isEqualTo(eur("20.00"));
    }

    // ---- path 3: rejection and compensation ----

    @Test
    void aRejectionRefundsTheWholeAmountAndEndsRefunded() {
        var view = receive("100.00");
        Saga saga = sagas.only();

        replies.handle(rejected(saga, RejectionReason.LOAN_CLOSED));

        assertThat(sagas.only().state()).isEqualTo(new SagaState.RefundPending(RefundReason.REJECTED, 0));
        assertThat(payments.rows.get(view.payment().id()).rejection()).isEqualTo(RejectionReason.LOAN_CLOSED);
        assertThat(publisher.ofType(RefundRequested.class).get(0).amount()).isEqualTo(eur("100.00"));

        refundWorker.process();

        assertThat(sagas.only().state()).isEqualTo(new SagaState.Refunded());
        PaymentRefunded refunded = publisher.ofType(PaymentRefunded.class).get(0);
        assertThat(refunded.amount()).isEqualTo(eur("100.00"));
        assertThat(refunded.reason()).isEqualTo(RejectionReason.LOAN_CLOSED);
        assertThat(publisher.ofType(PaymentCompleted.class)).isEmpty();
        var done = get.execute(view.payment().id());
        assertThat(done.status()).isEqualTo(Status.REFUNDED);
        assertThat(done.refunded()).isEqualTo(eur("100.00"));
    }

    // ---- duplicates, late and foreign replies ----

    @Test
    void theSameMessageDeliveredTwiceHasOneEffect() {
        receive("100.00");
        Saga saga = sagas.only();
        HandleLoanReply.Applied reply = applied(saga, "100.00", "0.00");

        replies.handle(reply);
        long version = sagas.only().version();
        replies.handle(reply);

        assertThat(sagas.only().version()).isEqualTo(version);
        assertThat(publisher.ofType(PaymentCompleted.class)).hasSize(1);
    }

    @Test
    void aSecondReplyUnderANewMessageIdIsIgnoredBySagaState() {
        receive("100.00");
        Saga saga = sagas.only();
        replies.handle(applied(saga, "100.00", "0.00"));

        replies.handle(applied(saga, "100.00", "0.00"));
        replies.handle(rejected(saga, RejectionReason.NOT_FOUND));

        assertThat(sagas.only().state()).isEqualTo(new SagaState.Completed());
        assertThat(publisher.ofType(PaymentCompleted.class)).hasSize(1);
        assertThat(publisher.ofType(RefundRequested.class)).isEmpty();
        assertThat(publisher.ofType(PaymentRefunded.class)).isEmpty();
    }

    @Test
    void aReplyAfterTheSagaFailedDoesNotReopenIt() {
        receive("100.00");
        Saga saga = sagas.only();
        for (int i = 0; i < 4; i++) {
            clock.advance(Duration.ofMinutes(6));
            sweeper.sweep();
        }
        assertThat(sagas.only().state()).isEqualTo(new SagaState.Failed(Step.APPLY_TO_LOAN));

        replies.handle(applied(saga, "100.00", "0.00"));

        assertThat(sagas.only().state()).isEqualTo(new SagaState.Failed(Step.APPLY_TO_LOAN));
        assertThat(publisher.ofType(PaymentCompleted.class)).isEmpty();
    }

    @Test
    void aReplyToACommandTheSagaNeverSentIsDropped() {
        receive("100.00");
        Saga saga = sagas.only();

        replies.handle(new HandleLoanReply.Applied(UUID.randomUUID(), saga.id().value(), UUID.randomUUID(),
                eur("100.00"), eur("0.00")));

        assertThat(sagas.only().state()).isEqualTo(new SagaState.AwaitingLoan(0));
    }

    @Test
    void aReplyForAnUnknownSagaIsDropped() {
        replies.handle(new HandleLoanReply.Rejected(UUID.randomUUID(), UUID.randomUUID(), UUID.randomUUID(),
                RejectionReason.NOT_FOUND));

        assertThat(publisher.messages).isEmpty();
    }

    // ---- the sweeper ----

    @Test
    void theSweeperLeavesASagaAloneBeforeItsDeadline() {
        receive("100.00");
        clock.advance(Duration.ofMinutes(4));

        assertThat(sweeper.sweep()).isZero();

        assertThat(publisher.ofType(ApplyPaymentToLoan.class)).hasSize(1);
    }

    @Test
    void aTimeoutResendsTheSameCommandId() {
        receive("100.00");
        Saga saga = sagas.only();
        clock.advance(Duration.ofMinutes(5));

        assertThat(sweeper.sweep()).isEqualTo(1);

        assertThat(sagas.only().state()).isEqualTo(new SagaState.AwaitingLoan(1));
        assertThat(sagas.only().deadline()).isEqualTo(clock.instant().plus(Duration.ofMinutes(5)));
        assertThat(publisher.ofType(ApplyPaymentToLoan.class)).hasSize(2)
                .extracting(ApplyPaymentToLoan::commandId).containsOnly(commandOf(saga));
    }

    @Test
    void afterThreeResendsTheNextTimeoutFailsTheSagaAndAlerts() {
        var view = receive("100.00");
        for (int i = 0; i < 4; i++) {
            clock.advance(Duration.ofMinutes(5));
            sweeper.sweep();
        }

        assertThat(publisher.ofType(ApplyPaymentToLoan.class)).hasSize(4);
        assertThat(sagas.only().state()).isEqualTo(new SagaState.Failed(Step.APPLY_TO_LOAN));
        assertThat(alerts.failedAt).containsExactly(Step.APPLY_TO_LOAN);
        assertThat(get.execute(view.payment().id()).status()).isEqualTo(Status.FAILED);

        clock.advance(Duration.ofHours(1));
        assertThat(sweeper.sweep()).isZero();
    }

    @Test
    void aReplyThatArrivedMeansTheSweeperHasNothingToResend() {
        receive("100.00");
        replies.handle(applied(sagas.only(), "100.00", "0.00"));
        clock.advance(Duration.ofMinutes(10));

        assertThat(sweeper.sweep()).isZero();
        assertThat(publisher.ofType(ApplyPaymentToLoan.class)).hasSize(1);
    }

    // ---- refund retries ----

    @Test
    void aRefundThatFailsIsRetriedAfterADelayAndThenCompletes() {
        receive("100.00");
        replies.handle(applied(sagas.only(), "90.00", "10.00"));
        gateway.failuresLeft = 2;

        assertThat(refundWorker.process()).isEqualTo(1);
        assertThat(sagas.only().state()).isEqualTo(new SagaState.RefundPending(RefundReason.EXCESS, 1));
        assertThat(refundWorker.process()).isZero(); // not due again yet
        clock.advance(Duration.ofSeconds(30));
        assertThat(refundWorker.process()).isEqualTo(1);
        assertThat(sagas.only().state()).isEqualTo(new SagaState.RefundPending(RefundReason.EXCESS, 2));
        clock.advance(Duration.ofSeconds(60));
        assertThat(refundWorker.process()).isEqualTo(1);

        assertThat(sagas.only().state()).isEqualTo(new SagaState.Completed());
        assertThat(gateway.attempts).hasSize(3);
        assertThat(alerts.failedAt).isEmpty();
    }

    @Test
    void aRefundThatKeepsFailingEndsFailedWithAnAlert() {
        var view = receive("100.00");
        replies.handle(rejected(sagas.only(), RejectionReason.CURRENCY_MISMATCH));
        gateway.failuresLeft = Integer.MAX_VALUE;

        for (int i = 0; i < 4; i++) {
            clock.advance(Duration.ofMinutes(5));
            refundWorker.process();
        }

        assertThat(gateway.attempts).hasSize(4);
        assertThat(sagas.only().state()).isEqualTo(new SagaState.Failed(Step.REFUND_FULL));
        assertThat(alerts.failedAt).containsExactly(Step.REFUND_FULL);
        assertThat(refunds.rows.get(view.payment().id()).status()).isEqualTo(Refund.Status.FAILED);
        assertThat(publisher.ofType(PaymentRefunded.class)).isEmpty();
        clock.advance(Duration.ofHours(1));
        assertThat(refundWorker.process()).isZero();
    }

    // ---- reading ----

    @Test
    void anUnknownPaymentIsNotFound() {
        assertThatThrownBy(() -> get.execute(PaymentId.newId())).isInstanceOf(PaymentNotFound.class);
    }

    @Test
    void aStaleSagaWriteIsAConcurrentModification() {
        receive("100.00");
        Saga stale = sagas.only();
        replies.handle(applied(stale, "100.00", "0.00"));

        assertThatThrownBy(() -> sagas.update(stale.moveTo(new SagaState.Failed(Step.APPLY_TO_LOAN), null)))
                .isInstanceOf(dev.architecturelearner.loanservicing.payments.application.error.ConcurrentModification.class);
        assertThat(new SagaId(stale.id().value())).isEqualTo(stale.id());
    }
}
