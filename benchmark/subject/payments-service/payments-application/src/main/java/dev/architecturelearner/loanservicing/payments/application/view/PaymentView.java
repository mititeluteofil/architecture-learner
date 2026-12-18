package dev.architecturelearner.loanservicing.payments.application.view;

import dev.architecturelearner.loanservicing.payments.domain.model.Payment;
import dev.architecturelearner.loanservicing.payments.domain.model.Refund;
import dev.architecturelearner.loanservicing.payments.domain.saga.PaymentAllocationSaga;

import java.util.List;

/** A payment with where its saga stands and the refunds made for it. */
public record PaymentView(Payment payment, PaymentAllocationSaga saga, List<Refund> refunds) {
    public PaymentView {
        refunds = List.copyOf(refunds);
    }
}
