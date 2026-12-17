package dev.architecturelearner.loanservicing.payments.application.service;

import dev.architecturelearner.loanservicing.payments.application.error.ConcurrentModification;
import dev.architecturelearner.loanservicing.payments.application.port.in.GetPayment;
import dev.architecturelearner.loanservicing.payments.application.port.in.HandleLoanReply;
import dev.architecturelearner.loanservicing.payments.application.port.in.TrackLoan;
import dev.architecturelearner.loanservicing.payments.domain.error.PaymentNotFound;
import dev.architecturelearner.loanservicing.payments.domain.model.RejectionReason;
import dev.architecturelearner.loanservicing.payments.domain.saga.PaymentAllocationSaga;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaState;
import org.junit.jupiter.api.Test;

import java.time.Duration;
import java.util.UUID;

import static dev.architecturelearner.loanservicing.payments.application.service.Fixtures.eur;
import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

class PaymentServicesTest {

    private final Fixtures f = new Fixtures();

    private HandleLoanReply.Applied applied(GetPayment.PaymentView view, String applied, String excess) {
        var command = f.messages.commands.get(f.messages.commands.size() - 1);
        return new HandleLoanReply.Applied(command.commandId(), command.sagaId(), view.paymentId(), eur(applied),
                eur(excess));
    }

    private HandleLoanReply.Rejected rejected(GetPayment.PaymentView view, RejectionReason reason) {
        var command = f.messages.commands.get(f.messages.commands.size() - 1);
        return new HandleLoanReply.Rejected(command.commandId(), command.sagaId(), view.paymentId(), reason);
    }

    // ---- ReceivePayment -----------------------------------------------------------------------------------------

    @Test
    void receivingAPaymentStoresItStartsTheSagaAndWritesTheCommand() {
        GetPayment.PaymentView view = f.receive("100.00");

        assertThat(view.state()).isInstanceOf(SagaState.AwaitingLoan.class);
        assertThat(f.payments.size()).isEqualTo(1);
        assertThat(f.messages.commands).hasSize(1);
        var command = f.messages.commands.get(0);
        assertThat(command.payment().amount()).isEqualTo(eur("100.00"));
        assertThat(command.sagaId()).isEqualTo(f.sagas.all().get(0).id());
        assertThat(((SagaState.AwaitingLoan) view.state()).commandId()).isEqualTo(command.commandId());
    }

    @Test
    void getPaymentShowsTheSagaState() {
        GetPayment.PaymentView view = f.receive("100.00");

        assertThat(f.get.handle(new GetPayment.Query(view.paymentId())).state()).isEqualTo(view.state());
        assertThatThrownBy(() -> f.get.handle(new GetPayment.Query(UUID.randomUUID())))
                .isInstanceOf(PaymentNotFound.class);
    }

    // ---- HandleLoanReply ----------------------------------------------------------------------------------------

    @Test
    void aFullApplicationCompletesThePaymentAndPublishesAnEvent() {
        GetPayment.PaymentView view = f.receive("100.00");

        f.replies.handle(UUID.randomUUID(), applied(view, "100.00", "0.00"));

        assertThat(f.get.handle(new GetPayment.Query(view.paymentId())).state()).isInstanceOf(SagaState.Completed.class);
        assertThat(f.messages.events).containsExactly("completed:100.00 EUR:0.00 EUR");
        assertThat(f.refunds.pending()).isEmpty();
    }

    @Test
    void anOverpaymentRequestsARefundOfTheExcess() {
        GetPayment.PaymentView view = f.receive("100.00");

        f.replies.handle(UUID.randomUUID(), applied(view, "80.00", "20.00"));

        assertThat(f.get.handle(new GetPayment.Query(view.paymentId())).state())
                .isInstanceOf(SagaState.RefundPending.class);
        assertThat(f.refunds.pending()).singleElement().satisfies(r -> assertThat(r.amount()).isEqualTo(eur("20.00")));
        assertThat(f.messages.events).isEmpty();
    }

    @Test
    void aRejectionRequestsARefundOfTheWholeAmount() {
        GetPayment.PaymentView view = f.receive("100.00");

        f.replies.handle(UUID.randomUUID(), rejected(view, RejectionReason.LOAN_CLOSED));

        assertThat(f.refunds.pending()).singleElement().satisfies(r -> assertThat(r.amount()).isEqualTo(eur("100.00")));
    }

    @Test
    void aRedeliveredReplyIsANoOp() {
        GetPayment.PaymentView view = f.receive("100.00");
        UUID messageId = UUID.randomUUID();
        var reply = applied(view, "80.00", "20.00");

        f.replies.handle(messageId, reply);
        long version = f.sagas.all().get(0).version();
        f.replies.handle(messageId, reply);

        assertThat(f.sagas.all().get(0).version()).isEqualTo(version);
        assertThat(f.refunds.pending()).hasSize(1);
    }

    @Test
    void aSecondCopyOfTheReplyWithAnotherEnvelopeIdIsIgnoredBySaga() {
        GetPayment.PaymentView view = f.receive("100.00");
        var reply = applied(view, "100.00", "0.00");

        f.replies.handle(UUID.randomUUID(), reply);
        f.replies.handle(UUID.randomUUID(), reply);

        assertThat(f.messages.events).hasSize(1);
    }

    @Test
    void aReplyForAnUnknownSagaIsDroppedButRemembered() {
        UUID messageId = UUID.randomUUID();

        f.replies.handle(messageId, new HandleLoanReply.Rejected(UUID.randomUUID(), UUID.randomUUID(),
                UUID.randomUUID(), RejectionReason.NOT_FOUND));

        assertThat(f.inbox.size()).isEqualTo(1);
        assertThat(f.refunds.pending()).isEmpty();
    }

    // ---- sweeper ------------------------------------------------------------------------------------------------

    @Test
    void theSweeperResendsTheSameCommandWhenTheReplyIsLate() {
        GetPayment.PaymentView view = f.receive("100.00");
        UUID commandId = f.messages.commands.get(0).commandId();

        assertThat(f.sweeper.sweep()).isZero();
        f.clock.advance(Duration.ofMinutes(6));
        assertThat(f.sweeper.sweep()).isEqualTo(1);

        assertThat(f.messages.commands).hasSize(2);
        assertThat(f.messages.commands.get(1).commandId()).isEqualTo(commandId);
        assertThat(((SagaState.AwaitingLoan) f.get.handle(new GetPayment.Query(view.paymentId())).state()).attempts())
                .isEqualTo(2);
    }

    @Test
    void afterTheThirdResendTheSagaFailsAndAnAlertIsRaised() {
        GetPayment.PaymentView view = f.receive("100.00");

        for (int i = 0; i < 4; i++) {
            f.clock.advance(Duration.ofMinutes(6));
            f.sweeper.sweep();
        }

        assertThat(f.messages.commands).hasSize(4);
        assertThat(f.get.handle(new GetPayment.Query(view.paymentId())).state()).isInstanceOf(SagaState.Failed.class);
        assertThat(f.alerts.causes).hasSize(1);
        f.clock.advance(Duration.ofMinutes(6));
        assertThat(f.sweeper.sweep()).isZero();
    }

    @Test
    void aReplyAfterAResendCompletesThePaymentOnce() {
        GetPayment.PaymentView view = f.receive("100.00");
        f.clock.advance(Duration.ofMinutes(6));
        f.sweeper.sweep();

        f.replies.handle(UUID.randomUUID(), applied(view, "100.00", "0.00"));
        f.replies.handle(UUID.randomUUID(), applied(view, "100.00", "0.00"));

        assertThat(f.messages.events).containsExactly("completed:100.00 EUR:0.00 EUR");
    }

    // ---- refund worker ------------------------------------------------------------------------------------------

    @Test
    void theRefundWorkerIssuesTheExcessRefundAndCompletesTheSaga() {
        GetPayment.PaymentView view = f.receive("100.00");
        f.replies.handle(UUID.randomUUID(), applied(view, "80.00", "20.00"));

        assertThat(f.refundWorker.issue()).isEqualTo(1);

        assertThat(f.gateway.issued).hasSize(1);
        assertThat(f.refunds.pending()).isEmpty();
        assertThat(f.get.handle(new GetPayment.Query(view.paymentId())).state()).isInstanceOf(SagaState.Completed.class);
        assertThat(f.messages.events).containsExactly("refundIssued:20.00 EUR", "completed:80.00 EUR:20.00 EUR");
        assertThat(f.refundWorker.issue()).isZero();
    }

    @Test
    void aRejectedPaymentEndsRefundedWithAnEvent() {
        GetPayment.PaymentView view = f.receive("100.00");
        f.replies.handle(UUID.randomUUID(), rejected(view, RejectionReason.NOT_FOUND));

        f.refundWorker.issue();

        assertThat(f.get.handle(new GetPayment.Query(view.paymentId())).state()).isInstanceOf(SagaState.Refunded.class);
        assertThat(f.messages.events).containsExactly("refundIssued:100.00 EUR", "refunded:100.00 EUR:NOT_FOUND");
    }

    @Test
    void aFailingGatewayLeavesTheRefundForTheNextRun() {
        GetPayment.PaymentView view = f.receive("100.00");
        f.replies.handle(UUID.randomUUID(), rejected(view, RejectionReason.LOAN_CLOSED));
        f.gateway.failure = new IllegalStateException("gateway down");

        assertThat(f.refundWorker.issue()).isZero();

        assertThat(f.refunds.pending()).singleElement().satisfies(r -> assertThat(r.attempts()).isEqualTo(1));
        assertThat(f.get.handle(new GetPayment.Query(view.paymentId())).state())
                .isInstanceOf(SagaState.RefundPending.class);
        assertThat(f.messages.events).isEmpty();

        f.gateway.failure = null;
        assertThat(f.refundWorker.issue()).isEqualTo(1);
        assertThat(f.get.handle(new GetPayment.Query(view.paymentId())).state()).isInstanceOf(SagaState.Refunded.class);
    }

    // ---- TrackLoan and the saga repository fake -----------------------------------------------------------------

    @Test
    void trackLoanKeepsTheCurrencyWhenALaterEventHasNone() {
        TrackLoanService track = new TrackLoanService(f.inbox, f.views);
        UUID loan = UUID.randomUUID();

        track.handle(UUID.randomUUID(), new TrackLoan.LoanChange(loan, "DRAFT", Fixtures.EUR));
        track.handle(UUID.randomUUID(), new TrackLoan.LoanChange(loan, "ACTIVE", null));

        assertThat(f.views.find(loan)).hasValueSatisfying(v -> {
            assertThat(v.state()).isEqualTo("ACTIVE");
            assertThat(v.currency()).isEqualTo(Fixtures.EUR);
        });
    }

    @Test
    void trackLoanIgnoresARedeliveredEvent() {
        TrackLoanService track = new TrackLoanService(f.inbox, f.views);
        UUID loan = UUID.randomUUID();
        UUID messageId = UUID.randomUUID();

        track.handle(messageId, new TrackLoan.LoanChange(loan, "ACTIVE", Fixtures.EUR));
        track.handle(messageId, new TrackLoan.LoanChange(loan, "CLOSED", null));

        assertThat(f.views.find(loan)).hasValueSatisfying(v -> assertThat(v.state()).isEqualTo("ACTIVE"));
    }

    @Test
    void savingASagaThatWasChangedMeanwhileIsAConflict() {
        f.receive("100.00");
        PaymentAllocationSaga one = f.sagas.all().get(0);
        PaymentAllocationSaga two = f.sagas.findById(one.id()).orElseThrow();
        f.sagas.save(one);

        assertThatThrownBy(() -> f.sagas.save(two)).isInstanceOf(ConcurrentModification.class);
    }
}
