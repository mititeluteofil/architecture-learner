package dev.architecturelearner.loanservicing.payments.application.port.out;

import dev.architecturelearner.loanservicing.payments.domain.model.Money;
import dev.architecturelearner.loanservicing.payments.domain.model.PaymentId;
import dev.architecturelearner.loanservicing.payments.domain.model.RefundId;

/** Sends money back to the payer. Idempotent by refund id: asking twice with the same id refunds once. */
public interface RefundGateway {

    void issue(RefundId id, PaymentId paymentId, Money amount);
}
