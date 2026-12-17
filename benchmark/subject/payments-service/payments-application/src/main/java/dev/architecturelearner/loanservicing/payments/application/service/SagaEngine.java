package dev.architecturelearner.loanservicing.payments.application.service;

import dev.architecturelearner.loanservicing.payments.application.port.out.PaymentMessagePublisher;
import dev.architecturelearner.loanservicing.payments.application.port.out.PaymentMessagePublisher.ApplyPaymentToLoan;
import dev.architecturelearner.loanservicing.payments.application.port.out.PaymentMessagePublisher.PaymentCompleted;
import dev.architecturelearner.loanservicing.payments.application.port.out.PaymentMessagePublisher.PaymentRefunded;
import dev.architecturelearner.loanservicing.payments.application.port.out.PaymentMessagePublisher.RefundRequested;
import dev.architecturelearner.loanservicing.payments.application.port.out.PaymentRepository;
import dev.architecturelearner.loanservicing.payments.application.port.out.RefundRepository;
import dev.architecturelearner.loanservicing.payments.application.port.out.SagaAlerts;
import dev.architecturelearner.loanservicing.payments.application.port.out.SagaRepository;
import dev.architecturelearner.loanservicing.payments.domain.model.Money;
import dev.architecturelearner.loanservicing.payments.domain.model.Payment;
import dev.architecturelearner.loanservicing.payments.domain.model.Refund;
import dev.architecturelearner.loanservicing.payments.domain.model.Saga;
import dev.architecturelearner.loanservicing.payments.domain.saga.PaymentAllocationSaga;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaEffect;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaEffect.Ignored;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaEffect.PublishCompleted;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaEffect.PublishRefunded;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaEffect.RaiseAlert;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaEffect.RecordApplication;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaEffect.RecordRejection;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaEffect.RequestRefund;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaEffect.SendApplyCommand;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaInput;
import dev.architecturelearner.loanservicing.payments.domain.saga.Step;
import dev.architecturelearner.loanservicing.payments.domain.saga.Transition;
import org.slf4j.Logger;
import org.slf4j.LoggerFactory;

import java.time.Clock;
import java.time.Duration;
import java.time.Instant;

/**
 * Runs one input through the saga and does what it asks, inside the caller's transaction: the saga's new state,
 * the payment's new facts, the refund and the outbox messages are written together or not at all (ADR-0020).
 */
final class SagaEngine {

    private static final Logger LOG = LoggerFactory.getLogger(SagaEngine.class);

    private final SagaRepository sagas;
    private final PaymentRepository payments;
    private final RefundRepository refunds;
    private final PaymentMessagePublisher publisher;
    private final SagaAlerts alerts;
    private final Clock clock;

    SagaEngine(SagaRepository sagas, PaymentRepository payments, RefundRepository refunds,
               PaymentMessagePublisher publisher, SagaAlerts alerts, Clock clock) {
        this.sagas = sagas;
        this.payments = payments;
        this.refunds = refunds;
        this.publisher = publisher;
        this.alerts = alerts;
        this.clock = clock;
    }

    /** Returns the saga as stored afterwards; an input that does not apply writes nothing. */
    Saga run(Saga saga, Payment payment, SagaInput input) {
        Transition transition = PaymentAllocationSaga.handle(saga.state(), input);
        if (transition.isIgnored()) {
            transition.effects().forEach(effect -> {
                if (effect instanceof Ignored ignored) {
                    LOG.info("Saga {} of payment {} ignored: {}", saga.id(), saga.paymentId(), ignored.reason());
                }
            });
            return saga;
        }
        Payment current = payment;
        for (SagaEffect effect : transition.effects()) {
            current = perform(effect, saga, current);
        }
        Duration dueIn = PaymentAllocationSaga.dueIn(transition.next());
        Instant deadline = dueIn == null ? null : clock.instant().plus(dueIn);
        Saga next = saga.moveTo(transition.next(), deadline);
        sagas.update(next);
        return new Saga(next.id(), next.paymentId(), next.state(), next.deadline(), next.version() + 1);
    }

    private Payment perform(SagaEffect effect, Saga saga, Payment payment) {
        switch (effect) {
            case SendApplyCommand send -> publisher.publish(new ApplyPaymentToLoan(saga.id(),
                    PaymentAllocationSaga.commandId(saga.id(), Step.APPLY_TO_LOAN), payment.id(), payment.loanId(),
                    payment.amount(), payment.receivedOn()));
            case RecordApplication record -> {
                Payment updated = payment.withApplication(record.applied(), record.excess());
                payments.save(updated);
                return updated;
            }
            case RecordRejection record -> {
                Payment updated = payment.withRejection(record.reason());
                payments.save(updated);
                return updated;
            }
            case RequestRefund request -> {
                Refund refund = Refund.request(payment.id(), payment.refundAmount(request.reason()), request.reason());
                refunds.save(refund);
                publisher.publish(new RefundRequested(refund.id(), saga.id(), payment.id(), payment.loanId(),
                        refund.amount(), refund.reason()));
            }
            case PublishCompleted completed -> publisher.publish(new PaymentCompleted(payment.id(), saga.id(),
                    payment.loanId(), payment.amount(), payment.appliedAmount().orElse(payment.amount()),
                    payment.excessAmount().orElse(Money.zero(payment.amount().currency()))));
            case PublishRefunded refunded -> publisher.publish(new PaymentRefunded(payment.id(), saga.id(),
                    payment.loanId(), payment.amount(), payment.rejection()));
            case RaiseAlert alert -> alerts.sagaFailed(saga.id(), payment.id(), alert.step(), alert.reason());
            case Ignored ignored -> LOG.info("Ignored: {}", ignored.reason());
        }
        return payment;
    }

}
