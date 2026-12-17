package dev.architecturelearner.loanservicing.payments.application.service;

import dev.architecturelearner.loanservicing.payments.application.port.in.GetPayment;
import dev.architecturelearner.loanservicing.payments.application.port.in.ReceivePayment;
import dev.architecturelearner.loanservicing.payments.application.port.out.LoanViews;
import dev.architecturelearner.loanservicing.payments.application.port.out.PaymentRepository;
import dev.architecturelearner.loanservicing.payments.application.port.out.SagaRepository;
import dev.architecturelearner.loanservicing.payments.domain.model.Payment;
import dev.architecturelearner.loanservicing.payments.domain.model.PaymentId;
import dev.architecturelearner.loanservicing.payments.domain.model.Saga;
import dev.architecturelearner.loanservicing.payments.domain.model.SagaId;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaInput;
import org.slf4j.Logger;
import org.slf4j.LoggerFactory;

import java.time.Clock;
import java.time.LocalDate;
import java.time.ZoneOffset;

public final class ReceivePaymentService implements ReceivePayment {

    private static final Logger LOG = LoggerFactory.getLogger(ReceivePaymentService.class);

    private final PaymentRepository payments;
    private final SagaRepository sagas;
    private final LoanViews loanViews;
    private final SagaEngine engine;
    private final Clock clock;

    ReceivePaymentService(PaymentRepository payments, SagaRepository sagas, LoanViews loanViews, SagaEngine engine,
                          Clock clock) {
        this.payments = payments;
        this.sagas = sagas;
        this.loanViews = loanViews;
        this.engine = engine;
        this.clock = clock;
    }

    @Override
    public GetPayment.View execute(Command command) {
        LocalDate receivedOn = command.receivedOn() != null ? command.receivedOn() : LocalDate.now(clock.withZone(ZoneOffset.UTC));
        Payment payment = Payment.receive(PaymentId.newId(), command.loanId(), command.amount(), receivedOn);
        // loan_view is a cache: it can warn, but only the loan decides (ADR-0022).
        loanViews.find(payment.loanId()).filter(view -> !view.currency().equals(payment.amount().currency()))
                .ifPresent(view -> LOG.warn("Payment {} is in {} but loan {} is in {}; the loan will decide",
                        payment.id(), payment.amount().currency(), payment.loanId(), view.currency()));
        payments.save(payment);
        Saga saga = Saga.start(SagaId.newId(), payment.id());
        sagas.insert(saga);
        Saga started = engine.run(saga, payment, new SagaInput.Start());
        return GetPaymentService.view(payment, started.state());
    }
}
