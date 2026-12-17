package dev.architecturelearner.loanservicing.payments.bootstrap.refund;

import dev.architecturelearner.loanservicing.payments.application.port.out.RefundGateway;
import dev.architecturelearner.loanservicing.payments.domain.model.Refund;
import org.slf4j.Logger;
import org.slf4j.LoggerFactory;

/** There is no payment provider in this subject (out of scope in P6): a refund is only logged, and always works. */
public final class LoggingRefundGateway implements RefundGateway {

    private static final Logger LOG = LoggerFactory.getLogger(LoggingRefundGateway.class);

    @Override
    public void refund(Refund refund) {
        LOG.info("Refunded {} {} of payment {} (refund {}, {})", refund.amount().amount().toPlainString(),
                refund.amount().currency().getCurrencyCode(), refund.paymentId(), refund.id(), refund.reason());
    }
}
