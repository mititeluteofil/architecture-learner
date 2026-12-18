package dev.architecturelearner.loanservicing.payments.application.port.in;

import dev.architecturelearner.loanservicing.payments.domain.model.PaymentId;
import dev.architecturelearner.loanservicing.payments.application.view.PaymentView;

public interface GetPayment {

    record Query(PaymentId id) {}

    PaymentView get(Query query);
}
