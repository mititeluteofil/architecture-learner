package dev.architecturelearner.loanservicing.payments.application.service;

import dev.architecturelearner.loanservicing.payments.application.port.in.SweepTimedOutSagas;
import dev.architecturelearner.loanservicing.payments.application.port.out.PaymentMessages;
import dev.architecturelearner.loanservicing.payments.application.port.out.PaymentRepository;
import dev.architecturelearner.loanservicing.payments.application.port.out.RefundRequests;
import dev.architecturelearner.loanservicing.payments.application.port.out.SagaAlerts;
import dev.architecturelearner.loanservicing.payments.application.port.out.SagaRepository;
import dev.architecturelearner.loanservicing.payments.domain.model.Payment;
import dev.architecturelearner.loanservicing.payments.domain.saga.PaymentAllocationSaga;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaInput;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaPolicy;
import dev.architecturelearner.loanservicing.payments.domain.saga.Transition;

import java.time.Clock;
import java.time.Instant;
import java.util.Objects;

/** ADR-0023: resend the same command (same {@code commandId}) when no reply came in time; fail after the last resend. */
public final class SweepTimedOutSagasService implements SweepTimedOutSagas {

    static final int BATCH = 50;

    private final PaymentRepository payments;
    private final SagaRepository sagas;
    private final SagaActions actions;
    private final Clock clock;
    private final SagaPolicy policy;

    public SweepTimedOutSagasService(PaymentRepository payments, SagaRepository sagas, PaymentMessages messages,
                                     RefundRequests refunds, SagaAlerts alerts, Clock clock, SagaPolicy policy) {
        this.payments = Objects.requireNonNull(payments, "payments");
        this.sagas = Objects.requireNonNull(sagas, "sagas");
        this.actions = new SagaActions(messages, refunds, alerts);
        this.clock = Objects.requireNonNull(clock, "clock");
        this.policy = Objects.requireNonNull(policy, "policy");
    }

    @Override
    public int sweep() {
        Instant now = clock.instant();
        int handled = 0;
        for (PaymentAllocationSaga saga : sagas.lockTimedOut(now, BATCH)) {
            Transition transition = saga.handle(new SagaInput.TimedOut(), now, policy);
            if (!transition.changed()) {
                continue;
            }
            Payment payment = payments.findById(saga.paymentId())
                    .orElseThrow(() -> new IllegalStateException("Saga " + saga.id() + " has no payment"));
            sagas.save(saga);
            actions.execute(transition, saga, payment);
            handled++;
        }
        return handled;
    }
}
