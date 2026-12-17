package dev.architecturelearner.loanservicing.payments.application.service;

import dev.architecturelearner.loanservicing.payments.application.port.in.GetPayment;
import dev.architecturelearner.loanservicing.payments.application.port.out.PaymentRepository;
import dev.architecturelearner.loanservicing.payments.application.port.out.SagaRepository;
import dev.architecturelearner.loanservicing.payments.domain.error.PaymentNotFound;
import dev.architecturelearner.loanservicing.payments.domain.model.Payment;

import java.util.Objects;

public final class GetPaymentService implements GetPayment {

    private final PaymentRepository payments;
    private final SagaRepository sagas;

    public GetPaymentService(PaymentRepository payments, SagaRepository sagas) {
        this.payments = Objects.requireNonNull(payments, "payments");
        this.sagas = Objects.requireNonNull(sagas, "sagas");
    }

    @Override
    public PaymentView handle(Query query) {
        Payment payment = payments.findById(query.paymentId())
                .orElseThrow(() -> new PaymentNotFound(query.paymentId()));
        var saga = sagas.findByPaymentId(query.paymentId())
                .orElseThrow(() -> new PaymentNotFound(query.paymentId()));
        return new PaymentView(payment.id().value(), payment.loanId(), payment.amount(), payment.receivedOn(),
                saga.state());
    }
}
