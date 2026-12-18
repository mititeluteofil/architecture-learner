package dev.architecturelearner.loanservicing.payments.application.service;

import dev.architecturelearner.loanservicing.payments.application.port.in.GetPayment.PaymentView;
import dev.architecturelearner.loanservicing.payments.application.port.in.ReceivePayment;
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
import java.util.Objects;
import java.util.UUID;

/**
 * Step 1 of the saga: the payment and the saga are stored and the command goes to the outbox, in the caller's
 * transaction. The saga is created in {@code Received} and moves to {@code AwaitingLoan} in the same transaction.
 */
public final class ReceivePaymentService implements ReceivePayment {

    private final PaymentRepository payments;
    private final SagaRepository sagas;
    private final SagaActions actions;
    private final Clock clock;
    private final SagaPolicy policy;

    public ReceivePaymentService(PaymentRepository payments, SagaRepository sagas, PaymentMessages messages,
                                 RefundRequests refunds, SagaAlerts alerts, Clock clock, SagaPolicy policy) {
        this.payments = Objects.requireNonNull(payments, "payments");
        this.sagas = Objects.requireNonNull(sagas, "sagas");
        this.actions = new SagaActions(messages, refunds, alerts);
        this.clock = Objects.requireNonNull(clock, "clock");
        this.policy = Objects.requireNonNull(policy, "policy");
    }

    @Override
    public PaymentView handle(Command command) {
        Payment payment = Payment.receive(command.loanId(), command.amount(), command.receivedOn());
        payments.save(payment);
        PaymentAllocationSaga saga = PaymentAllocationSaga.start(payment.id().value(), payment.loanId(),
                payment.amount());
        Transition transition = saga.handle(new SagaInput.Start(UUID.randomUUID()), clock.instant(), policy);
        sagas.save(saga);
        actions.execute(transition, saga, payment);
        return new PaymentView(payment.id().value(), payment.loanId(), payment.amount(), payment.receivedOn(),
                saga.state());
    }
}
