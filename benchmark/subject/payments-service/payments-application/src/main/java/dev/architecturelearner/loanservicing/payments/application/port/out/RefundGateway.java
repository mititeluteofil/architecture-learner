package dev.architecturelearner.loanservicing.payments.application.port.out;

import dev.architecturelearner.loanservicing.payments.domain.model.Money;

import java.util.UUID;

/** The outside world that gives money back. Must be idempotent per {@code refundId}; throws when it cannot refund. */
public interface RefundGateway {

    void issue(UUID refundId, UUID paymentId, Money amount);
}
