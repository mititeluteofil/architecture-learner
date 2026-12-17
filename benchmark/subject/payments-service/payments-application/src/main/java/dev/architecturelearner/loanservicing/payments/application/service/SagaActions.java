package dev.architecturelearner.loanservicing.payments.application.service;

import dev.architecturelearner.loanservicing.payments.application.port.out.PaymentMessages;
import dev.architecturelearner.loanservicing.payments.application.port.out.RefundRequests;
import dev.architecturelearner.loanservicing.payments.application.port.out.SagaAlerts;
import dev.architecturelearner.loanservicing.payments.domain.model.Payment;
import dev.architecturelearner.loanservicing.payments.domain.saga.PaymentAllocationSaga;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaAction;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaAction.PublishPaymentCompleted;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaAction.PublishPaymentRefunded;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaAction.RaiseFailureAlert;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaAction.RequestRefund;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaAction.SendApplyPaymentCommand;
import dev.architecturelearner.loanservicing.payments.domain.saga.Transition;

import java.util.Objects;

/** Turns the actions a saga asks for into port calls. The switch has no {@code default}: a new action must be handled. */
final class SagaActions {

    private final PaymentMessages messages;
    private final RefundRequests refunds;
    private final SagaAlerts alerts;

    SagaActions(PaymentMessages messages, RefundRequests refunds, SagaAlerts alerts) {
        this.messages = Objects.requireNonNull(messages, "messages");
        this.refunds = Objects.requireNonNull(refunds, "refunds");
        this.alerts = Objects.requireNonNull(alerts, "alerts");
    }

    void execute(Transition transition, PaymentAllocationSaga saga, Payment payment) {
        for (SagaAction action : transition.actions()) {
            switch (action) {
                case SendApplyPaymentCommand send -> messages.applyPaymentToLoan(saga.id(), send.commandId(), payment);
                case RequestRefund request ->
                        refunds.request(request.refundId(), payment.id().value(), saga.id(), request.amount());
                case PublishPaymentCompleted done ->
                        messages.paymentCompleted(payment, done.applied(), done.refunded());
                case PublishPaymentRefunded refunded ->
                        messages.paymentRefunded(payment, refunded.refunded(), refunded.reason());
                case RaiseFailureAlert alert -> alerts.sagaFailed(saga.id(), payment.id().value(), alert.cause());
            }
        }
    }
}
