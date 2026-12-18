package dev.architecturelearner.loanservicing.payments.application.service;

import dev.architecturelearner.loanservicing.payments.domain.error.PaymentNotFound;
import dev.architecturelearner.loanservicing.payments.application.port.in.GetPayment;
import dev.architecturelearner.loanservicing.payments.application.port.out.PaymentRepository;
import dev.architecturelearner.loanservicing.payments.application.port.out.RefundRepository;
import dev.architecturelearner.loanservicing.payments.application.port.out.SagaRepository;
import dev.architecturelearner.loanservicing.payments.application.view.PaymentView;

public final class GetPaymentService implements GetPayment {

    private final PaymentRepository payments;
    private final SagaRepository sagas;
    private final RefundRepository refunds;

    public GetPaymentService(PaymentRepository payments, SagaRepository sagas, RefundRepository refunds) {
        this.payments = payments;
        this.sagas = sagas;
        this.refunds = refunds;
    }

    @Override
    public PaymentView get(Query query) {
        var payment = payments.findById(query.id())
            .orElseThrow(() -> new PaymentNotFound(query.id().toString()));
        var saga = sagas.findByPaymentId(payment.id()).orElseThrow(() -> new PaymentNotFound(query.id().toString()));
        return new PaymentView(payment, saga, refunds.findForPayment(payment.id()));
    }
}
