package dev.architecturelearner.loanservicing.payments.bootstrap.adapter;

import dev.architecturelearner.loanservicing.payments.application.port.out.RefundGateway;
import dev.architecturelearner.loanservicing.payments.domain.model.Money;
import dev.architecturelearner.loanservicing.payments.domain.model.PaymentId;
import dev.architecturelearner.loanservicing.payments.domain.model.RefundId;
import org.slf4j.Logger;
import org.slf4j.LoggerFactory;

import java.util.Set;
import java.util.concurrent.ConcurrentHashMap;

/**
 * The fake refund gateway: no real money moves (a payment provider is out of scope), it logs. Like a real one it is
 * idempotent by refund id, so the retries of the refund step never refund twice.
 */
public final class LoggingRefundGateway implements RefundGateway {

    private static final Logger log = LoggerFactory.getLogger(LoggingRefundGateway.class);

    private final Set<RefundId> issued = ConcurrentHashMap.newKeySet();

    @Override
    public void issue(RefundId id, PaymentId paymentId, Money amount) {
        if (issued.add(id)) {
            log.info("Refund {} issued: {} {} back to the payer of payment {}", id, amount.amount().toPlainString(),
                amount.currency().getCurrencyCode(), paymentId);
        } else {
            log.info("Refund {} was already issued, nothing to do", id);
        }
    }
}
