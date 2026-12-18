package dev.architecturelearner.loanservicing.payments.application.service;

import dev.architecturelearner.loanservicing.payments.domain.error.PaymentNotFound;
import dev.architecturelearner.loanservicing.payments.domain.event.PaymentCompleted;
import dev.architecturelearner.loanservicing.payments.domain.event.PaymentFailed;
import dev.architecturelearner.loanservicing.payments.domain.event.PaymentRefunded;
import dev.architecturelearner.loanservicing.payments.domain.model.Payment;
import dev.architecturelearner.loanservicing.payments.domain.model.Refund;
import dev.architecturelearner.loanservicing.payments.domain.saga.PaymentAllocationSaga;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaEffect;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaInput;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaPolicy;
import dev.architecturelearner.loanservicing.payments.domain.saga.Transition;
import dev.architecturelearner.loanservicing.payments.application.port.out.PaymentRepository;
import dev.architecturelearner.loanservicing.payments.application.port.out.RefundRepository;
import dev.architecturelearner.loanservicing.payments.application.port.out.SagaAlerts;
import dev.architecturelearner.loanservicing.payments.application.port.out.SagaMessages;
import dev.architecturelearner.loanservicing.payments.application.port.out.SagaRepository;

import java.time.Clock;
import java.time.Instant;
import java.time.LocalDate;

/**
 * Feeds one input to a saga, stores the result and runs the effects, all in the caller's transaction: the saga row,
 * the refund row and the outbox rows commit together or not at all.
 */
final class SagaCoordinator {

    private final SagaRepository sagas;
    private final PaymentRepository payments;
    private final RefundRepository refunds;
    private final SagaMessages messages;
    private final SagaAlerts alerts;
    private final Clock clock;
    private final SagaPolicy policy;

    SagaCoordinator(SagaRepository sagas, PaymentRepository payments, RefundRepository refunds, SagaMessages messages,
                    SagaAlerts alerts, Clock clock, SagaPolicy policy) {
        this.sagas = sagas;
        this.payments = payments;
        this.refunds = refunds;
        this.messages = messages;
        this.alerts = alerts;
        this.clock = clock;
        this.policy = policy;
    }

    /** Returns the saga as stored afterwards (with its new version), or the same saga if the input was ignored. */
    PaymentAllocationSaga apply(PaymentAllocationSaga saga, SagaInput input) {
        Transition transition = saga.handle(input, policy);
        if (!transition.changed()) {
            return saga;
        }
        PaymentAllocationSaga next = transition.saga();
        sagas.update(next);
        for (SagaEffect effect : transition.effects()) {
            run(next, effect);
        }
        return next.withVersion(next.version() + 1);
    }

    Instant now() {
        return clock.instant();
    }

    private void run(PaymentAllocationSaga saga, SagaEffect effect) {
        LocalDate today = LocalDate.now(clock);
        switch (effect) {
            case SagaEffect.SendCommand send -> {
                Payment payment = payments.findById(saga.paymentId())
                    .orElseThrow(() -> new PaymentNotFound(saga.paymentId().toString()));
                messages.sendApplyPayment(new SagaMessages.ApplyPaymentToLoan(saga.id(), saga.commandId(),
                    saga.paymentId(), saga.loanId(), saga.amount(), payment.receivedOn()));
            }
            case SagaEffect.RequestRefund request -> refunds.insertIfAbsent(
                Refund.pending(saga.paymentId(), saga.id(), request.amount(), request.cause(), clock.instant()));
            case SagaEffect.PublishCompleted done -> messages.publish(new PaymentCompleted(saga.paymentId(),
                saga.loanId(), saga.amount(), done.applied(), done.refunded(), today));
            case SagaEffect.PublishRefunded done -> messages.publish(new PaymentRefunded(saga.paymentId(),
                saga.loanId(), done.refunded(), done.reason(), today));
            case SagaEffect.GiveUp giveUp -> {
                alerts.sagaFailed(saga.id(), saga.paymentId(), giveUp.reason());
                messages.publish(new PaymentFailed(saga.paymentId(), saga.loanId(), giveUp.reason(), today));
            }
        }
    }
}
