package dev.architecturelearner.loanservicing.payments.bootstrap;

import dev.architecturelearner.loanservicing.payments.application.port.out.RefundGateway;
import dev.architecturelearner.loanservicing.payments.domain.model.Money;
import org.slf4j.Logger;
import org.slf4j.LoggerFactory;

import java.util.UUID;

/** The fake gateway of the spec: there is no real payment provider, so a refund is only logged. Idempotent by nature. */
class LoggingRefundGateway implements RefundGateway {

    private static final Logger LOG = LoggerFactory.getLogger(LoggingRefundGateway.class);

    @Override
    public void issue(UUID refundId, UUID paymentId, Money amount) {
        LOG.info("Refund {} of {} issued for payment {}", refundId, amount, paymentId);
    }
}
