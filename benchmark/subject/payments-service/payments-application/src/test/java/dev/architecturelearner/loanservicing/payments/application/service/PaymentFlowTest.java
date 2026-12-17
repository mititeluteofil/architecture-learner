package dev.architecturelearner.loanservicing.payments.application.service;

import dev.architecturelearner.loanservicing.payments.application.fixture.World;
import dev.architecturelearner.loanservicing.payments.application.port.in.GetPayment;
import dev.architecturelearner.loanservicing.payments.application.port.in.HandleLoanReply;
import dev.architecturelearner.loanservicing.payments.application.port.in.ReceivePayment;
import dev.architecturelearner.loanservicing.payments.application.view.PaymentView;
import dev.architecturelearner.loanservicing.payments.domain.error.IdempotencyConflict;
import dev.architecturelearner.loanservicing.payments.domain.error.InvalidPayment;
import dev.architecturelearner.loanservicing.payments.domain.error.PaymentNotFound;
import dev.architecturelearner.loanservicing.payments.domain.event.PaymentCompleted;
import dev.architecturelearner.loanservicing.payments.domain.event.PaymentFailed;
import dev.architecturelearner.loanservicing.payments.domain.event.PaymentRefunded;
import dev.architecturelearner.loanservicing.payments.domain.event.RefundIssued;
import dev.architecturelearner.loanservicing.payments.domain.model.CommandId;
import dev.architecturelearner.loanservicing.payments.domain.model.LoanId;
import dev.architecturelearner.loanservicing.payments.domain.model.Money;
import dev.architecturelearner.loanservicing.payments.domain.model.PaymentId;
import dev.architecturelearner.loanservicing.payments.domain.model.Refund;
import dev.architecturelearner.loanservicing.payments.domain.model.RefundCause;
import dev.architecturelearner.loanservicing.payments.domain.model.RefundStatus;
import dev.architecturelearner.loanservicing.payments.domain.model.RejectionReason;
import dev.architecturelearner.loanservicing.payments.domain.model.SagaId;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaState;
import org.junit.jupiter.api.Test;

import java.time.Duration;
import java.time.LocalDate;
import java.util.UUID;

import static dev.architecturelearner.loanservicing.payments.application.fixture.World.eur;
import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

/** The use cases against in-memory fakes: the three saga paths, idempotency, timeouts and the refund step. */
class PaymentFlowTest {

    private final World world = new World();
    private final LoanId loan = new LoanId(UUID.randomUUID());

    private PaymentView receive(String amount, String key) {
        return world.receive.receive(new ReceivePayment.Command(loan, eur(amount), LocalDate.parse("2030-01-15"), key));
    }

    private HandleLoanReply.Applied applied(PaymentView view, String applied, String excess) {
        return new HandleLoanReply.Applied(view.saga().id(), view.saga().commandId(), eur(applied), eur(excess));
    }

    private SagaState state(PaymentView view) {
        return world.get.get(new GetPayment.Query(view.payment().id())).saga().state();
    }

    // ---- receiving -----------------------------------------------------------------------------------------

    @Test
    void receivingAPaymentStoresItAndSendsTheCommandOnce() {
        PaymentView view = receive("150.00", "key-1");

        assertThat(view.saga().state()).isEqualTo(new SagaState.AwaitingLoan());
        assertThat(view.saga().deadline()).isEqualTo(world.clock.instant().plus(World.POLICY.timeout()));
        assertThat(world.commands).singleElement().satisfies(command -> {
            assertThat(command.sagaId()).isEqualTo(view.saga().id());
            assertThat(command.commandId()).isEqualTo(view.saga().commandId());
            assertThat(command.paymentId()).isEqualTo(view.payment().id());
            assertThat(command.loanId()).isEqualTo(loan);
            assertThat(command.amount()).isEqualTo(eur("150"));
            assertThat(command.receivedOn()).isEqualTo(LocalDate.parse("2030-01-15"));
        });
    }

    @Test
    void replayingTheSameKeyReturnsTheSamePaymentWithoutANewCommand() {
        PaymentView first = receive("150.00", "key-1");
        PaymentView second = receive("150.00", "key-1");

        assertThat(second.payment()).isEqualTo(first.payment());
        assertThat(second.saga().id()).isEqualTo(first.saga().id());
        assertThat(world.commands).hasSize(1);
        assertThat(world.store.payments).hasSize(1);
    }

    @Test
    void theSameKeyWithAnotherAmountIsAConflict() {
        receive("150.00", "key-1");

        assertThatThrownBy(() -> receive("151.00", "key-1")).isInstanceOf(IdempotencyConflict.class);
        assertThat(world.commands).hasSize(1);
    }

    @Test
    void aPaymentThatIsNotPositiveOrHasNoKeyIsRejected() {
        assertThatThrownBy(() -> receive("0", "key-1")).isInstanceOf(InvalidPayment.class);
        assertThatThrownBy(() -> receive("-5", "key-2")).isInstanceOf(InvalidPayment.class);
        assertThatThrownBy(() -> receive("5", " ")).isInstanceOf(InvalidPayment.class);
        assertThat(world.store.payments).isEmpty();
        assertThat(world.commands).isEmpty();
    }

    @Test
    void anUnknownPaymentIsNotFound() {
        assertThatThrownBy(() -> world.get.get(new GetPayment.Query(PaymentId.newId())))
            .isInstanceOf(PaymentNotFound.class);
    }

    // ---- the three paths -----------------------------------------------------------------------------------

    @Test
    void anExactPaymentIsAppliedAndCompleted() {
        PaymentView view = receive("150", "key-1");

        world.replies.handle(applied(view, "150", "0"));

        assertThat(state(view)).isEqualTo(new SagaState.Completed());
        assertThat(world.store.refunds).isEmpty();
        assertThat(world.events).singleElement().isInstanceOf(PaymentCompleted.class);
        PaymentCompleted event = (PaymentCompleted) world.events.get(0);
        assertThat(event.applied()).isEqualTo(eur("150"));
        assertThat(event.refunded()).isEqualTo(Money.zero(World.EUR));
    }

    @Test
    void anOverpaymentRefundsTheExcessAndThenCompletes() {
        PaymentView view = receive("150", "key-1");

        world.replies.handle(applied(view, "100", "50"));

        assertThat(state(view)).isEqualTo(new SagaState.RefundPending(RefundCause.EXCESS));
        assertThat(world.store.refunds.values()).singleElement().satisfies(refund -> {
            assertThat(refund.amount()).isEqualTo(eur("50"));
            assertThat(refund.status()).isEqualTo(RefundStatus.PENDING);
        });
        assertThat(world.events).as("nothing is announced before the money went back").isEmpty();

        assertThat(world.refundWorker.issuePending()).isEqualTo(1);

        assertThat(state(view)).isEqualTo(new SagaState.Completed());
        assertThat(world.issued).singleElement().satisfies(issued -> assertThat(issued.amount()).isEqualTo(eur("50")));
        assertThat(world.events).hasSize(2);
        assertThat(world.events.get(0)).isInstanceOf(RefundIssued.class);
        assertThat(world.events.get(1)).isInstanceOf(PaymentCompleted.class);
        assertThat(((PaymentCompleted) world.events.get(1)).refunded()).isEqualTo(eur("50"));
        assertThat(world.refundWorker.issuePending()).as("nothing left to do").isZero();
    }

    @Test
    void aRejectionRefundsTheWholePaymentAndEndsRefunded() {
        PaymentView view = receive("150", "key-1");

        world.replies.handle(new HandleLoanReply.Rejected(view.saga().id(), view.saga().commandId(),
            RejectionReason.LOAN_CLOSED));
        assertThat(state(view)).isEqualTo(new SagaState.RefundPending(RefundCause.REJECTED));
        world.refundWorker.issuePending();

        assertThat(state(view)).isEqualTo(new SagaState.Refunded());
        assertThat(world.issued).singleElement().satisfies(issued -> assertThat(issued.amount()).isEqualTo(eur("150")));
        assertThat(world.events.get(1)).isInstanceOfSatisfying(PaymentRefunded.class, event -> {
            assertThat(event.refunded()).isEqualTo(eur("150"));
            assertThat(event.reason()).isEqualTo(RejectionReason.LOAN_CLOSED);
        });
    }

    // ---- duplicates, unknown sagas -------------------------------------------------------------------------

    @Test
    void aDuplicateReplyDoesNotRefundTwice() {
        PaymentView view = receive("150", "key-1");

        world.replies.handle(applied(view, "100", "50"));
        world.replies.handle(applied(view, "100", "50"));
        world.refundWorker.issuePending();
        world.replies.handle(applied(view, "100", "50"));

        assertThat(world.store.refunds).hasSize(1);
        assertThat(world.issued).hasSize(1);
        assertThat(world.events.stream().filter(PaymentCompleted.class::isInstance)).hasSize(1);
    }

    @Test
    void aReplyForAnUnknownSagaIsIgnored() {
        world.replies.handle(new HandleLoanReply.Applied(SagaId.newId(), CommandId.newId(), eur("1"),
            eur("0")));

        assertThat(world.events).isEmpty();
        assertThat(world.store.sagas).isEmpty();
    }

    // ---- timeouts ------------------------------------------------------------------------------------------

    @Test
    void theSweeperLeavesASagaAloneUntilItsDeadline() {
        receive("150", "key-1");
        world.clock.advance(Duration.ofMinutes(4));

        assertThat(world.sweeper.sweep()).isZero();
        assertThat(world.commands).hasSize(1);
    }

    @Test
    void theSweeperResendsTheSameCommandThenFailsAndRaisesTheAlert() {
        PaymentView view = receive("150", "key-1");

        for (int resend = 1; resend <= 3; resend++) {
            world.clock.advance(World.POLICY.timeout());
            assertThat(world.sweeper.sweep()).isEqualTo(1);
            assertThat(world.commands).hasSize(1 + resend);
        }
        assertThat(world.commands).allSatisfy(command ->
            assertThat(command.commandId()).isEqualTo(view.saga().commandId()));
        assertThat(world.alerts).isEmpty();

        world.clock.advance(World.POLICY.timeout());
        assertThat(world.sweeper.sweep()).isEqualTo(1);

        assertThat(state(view)).isEqualTo(new SagaState.Failed());
        assertThat(world.alerts).singleElement().asString().contains(view.saga().id().toString());
        assertThat(world.events).singleElement().isInstanceOf(PaymentFailed.class);
        world.clock.advance(Duration.ofDays(1));
        assertThat(world.sweeper.sweep()).as("a failed saga is not swept again").isZero();
    }

    @Test
    void aReplyAfterTheSagaFailedIsHonouredSoNoMoneyIsStuck() {
        PaymentView view = receive("150", "key-1");
        for (int i = 0; i <= 3; i++) {
            world.clock.advance(World.POLICY.timeout());
            world.sweeper.sweep();
        }
        assertThat(state(view)).isEqualTo(new SagaState.Failed());

        world.replies.handle(applied(view, "100", "50"));
        world.refundWorker.issuePending();

        assertThat(state(view)).isEqualTo(new SagaState.Completed());
        assertThat(world.issued).hasSize(1);
    }

    @Test
    void aReplyArrivingBeforeTheSweeperMeansNoResend() {
        PaymentView view = receive("150", "key-1");
        world.replies.handle(applied(view, "150", "0"));
        world.clock.advance(Duration.ofHours(1));

        assertThat(world.sweeper.sweep()).isZero();
        assertThat(world.commands).hasSize(1);
    }

    // ---- the refund step -----------------------------------------------------------------------------------

    @Test
    void aFailingRefundStaysPendingIsRetriedWithTheSameIdAndIssuesOnce() {
        PaymentView view = receive("150", "key-1");
        world.replies.handle(applied(view, "100", "50"));
        world.gatewayFailures = 1;

        assertThat(world.refundWorker.issuePending()).isZero();

        assertThat(world.store.refunds.values()).singleElement().satisfies(refund -> {
            assertThat(refund.status()).isEqualTo(RefundStatus.PENDING);
            assertThat(refund.attempts()).isEqualTo(1);
            assertThat(refund.lastError()).contains("gateway is down");
        });
        assertThat(state(view)).isEqualTo(new SagaState.RefundPending(RefundCause.EXCESS));

        assertThat(world.refundWorker.issuePending()).isEqualTo(1);

        assertThat(world.issued).hasSize(1);
        assertThat(world.issued.get(0).id()).isEqualTo(
            Refund.idFor(view.saga().id()));
        assertThat(state(view)).isEqualTo(new SagaState.Completed());
    }
}
