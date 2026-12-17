package dev.architecturelearner.loanservicing.payments.adapter.messaging;

import dev.architecturelearner.loanservicing.payments.application.port.in.IssueRequestedRefunds;
import dev.architecturelearner.loanservicing.payments.application.port.in.SweepTimedOutSagas;
import org.slf4j.Logger;
import org.slf4j.LoggerFactory;
import org.springframework.scheduling.annotation.Scheduled;
import org.springframework.stereotype.Component;

/**
 * The two background workers of the saga: the sweeper that resends overdue commands (ADR-0023) and the refund
 * worker. Each run is one use-case call, which is its own transaction; a failed run is retried at the next tick.
 * ISO-8601 durations, because {@code @Scheduled} does not read {@code 500ms}.
 */
@Component
public class SagaScheduler {

    private static final Logger LOG = LoggerFactory.getLogger(SagaScheduler.class);

    private final SweepTimedOutSagas sweeper;
    private final IssueRequestedRefunds refundWorker;

    public SagaScheduler(SweepTimedOutSagas sweeper, IssueRequestedRefunds refundWorker) {
        this.sweeper = sweeper;
        this.refundWorker = refundWorker;
    }

    @Scheduled(fixedDelayString = "${payments.saga.sweep-interval:PT30S}",
            initialDelayString = "${payments.saga.sweep-initial-delay:PT30S}")
    void sweep() {
        try {
            int handled = sweeper.sweep();
            if (handled > 0) {
                LOG.info("Saga sweeper resent or failed {} sagas", handled);
            }
        } catch (RuntimeException e) {
            LOG.warn("Saga sweep failed: {}", e.toString());
        }
    }

    @Scheduled(fixedDelayString = "${payments.refunds.interval:PT5S}",
            initialDelayString = "${payments.refunds.initial-delay:PT5S}")
    void issueRefunds() {
        try {
            int issued = refundWorker.issue();
            if (issued > 0) {
                LOG.info("Refund worker issued {} refunds", issued);
            }
        } catch (RuntimeException e) {
            LOG.warn("Refund run failed: {}", e.toString());
        }
    }
}
