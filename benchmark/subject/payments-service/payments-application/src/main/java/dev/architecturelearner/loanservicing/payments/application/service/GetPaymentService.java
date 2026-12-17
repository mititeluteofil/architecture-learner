package dev.architecturelearner.loanservicing.payments.application.service;

import dev.architecturelearner.loanservicing.payments.application.port.in.GetPayment;
import dev.architecturelearner.loanservicing.payments.application.port.in.GetPayment.Status;
import dev.architecturelearner.loanservicing.payments.application.port.in.GetPayment.View;
import dev.architecturelearner.loanservicing.payments.application.port.out.PaymentRepository;
import dev.architecturelearner.loanservicing.payments.application.port.out.SagaRepository;
import dev.architecturelearner.loanservicing.payments.domain.error.PaymentNotFound;
import dev.architecturelearner.loanservicing.payments.domain.model.Money;
import dev.architecturelearner.loanservicing.payments.domain.model.Payment;
import dev.architecturelearner.loanservicing.payments.domain.model.PaymentId;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaState;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaState.Applied;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaState.AwaitingLoan;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaState.Completed;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaState.Failed;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaState.Received;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaState.RefundPending;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaState.Refunded;

public final class GetPaymentService implements GetPayment {

    private final PaymentRepository payments;
    private final SagaRepository sagas;

    public GetPaymentService(PaymentRepository payments, SagaRepository sagas) {
        this.payments = payments;
        this.sagas = sagas;
    }

    @Override
    public View execute(PaymentId id) {
        Payment payment = payments.findById(id).orElseThrow(() -> new PaymentNotFound("Payment " + id + " not found"));
        SagaState state = sagas.findByPaymentId(id)
                .orElseThrow(() -> new PaymentNotFound("Payment " + id + " has no saga")).state();
        return view(payment, state);
    }

    static View view(Payment payment, SagaState state) {
        Status status = switch (state) {
            case Received received -> Status.RECEIVED;
            case AwaitingLoan awaiting -> Status.AWAITING_LOAN;
            case Applied applied -> Status.AWAITING_LOAN;
            case RefundPending pending -> Status.REFUND_PENDING;
            case Completed completed -> Status.COMPLETED;
            case Refunded refunded -> Status.REFUNDED;
            case Failed failed -> Status.FAILED;
        };
        Money refunded = switch (status) {
            case COMPLETED -> payment.excessAmount().orElse(null);
            case REFUNDED -> payment.amount();
            default -> null;
        };
        return new View(payment, status, refunded);
    }
}
