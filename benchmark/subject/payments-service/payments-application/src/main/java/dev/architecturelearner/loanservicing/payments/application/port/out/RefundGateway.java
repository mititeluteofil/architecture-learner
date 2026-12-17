package dev.architecturelearner.loanservicing.payments.application.port.out;

import dev.architecturelearner.loanservicing.payments.domain.model.Refund;

/** Returns money to the payer. The refund id is the idempotency key towards the provider. */
public interface RefundGateway {

    /** Returns normally if the money went back; throws if it did not. */
    void refund(Refund refund);
}
