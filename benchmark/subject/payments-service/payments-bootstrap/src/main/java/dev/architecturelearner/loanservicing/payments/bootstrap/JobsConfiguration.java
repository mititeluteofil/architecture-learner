package dev.architecturelearner.loanservicing.payments.bootstrap;

import dev.architecturelearner.loanservicing.payments.application.port.in.IssueRefunds;
import dev.architecturelearner.loanservicing.payments.application.port.in.SweepSagas;
import org.slf4j.Logger;
import org.slf4j.LoggerFactory;
import org.springframework.boot.autoconfigure.condition.ConditionalOnProperty;
import org.springframework.context.annotation.Bean;
import org.springframework.context.annotation.Configuration;
import org.springframework.scheduling.annotation.EnableScheduling;
import org.springframework.scheduling.annotation.Scheduled;

/**
 * Turns on the scheduled work: the outbox relay, the saga sweeper and the refund worker.
 * {@code payments.jobs.enabled=false} switches all of it off.
 */
@Configuration(proxyBeanMethods = false)
@EnableScheduling
@ConditionalOnProperty(name = "payments.jobs.enabled", havingValue = "true", matchIfMissing = true)
public class JobsConfiguration {

    @Bean
    SagaSweeperJob sagaSweeperJob(SweepSagas sweeper) {
        return new SagaSweeperJob(sweeper);
    }

    @Bean
    RefundWorkerJob refundWorkerJob(IssueRefunds refunds) {
        return new RefundWorkerJob(refunds);
    }

    /** Resends commands that got no reply in time, and gives up after the last resend. */
    static final class SagaSweeperJob {
        private static final Logger log = LoggerFactory.getLogger(SagaSweeperJob.class);
        private final SweepSagas sweeper;

        SagaSweeperJob(SweepSagas sweeper) {
            this.sweeper = sweeper;
        }

        @Scheduled(fixedDelayString = "${payments.sweeper.interval-ms:30000}")
        void run() {
            try {
                int acted = sweeper.sweep();
                if (acted > 0) {
                    log.info("Saga sweeper acted on {} saga(s)", acted);
                }
            } catch (RuntimeException e) {
                log.warn("Saga sweep failed, it will run again: {}", e.toString());
            }
        }
    }

    /** Sends pending refunds back; a failing refund stays pending and is tried again. */
    static final class RefundWorkerJob {
        private static final Logger log = LoggerFactory.getLogger(RefundWorkerJob.class);
        private final IssueRefunds refunds;

        RefundWorkerJob(IssueRefunds refunds) {
            this.refunds = refunds;
        }

        @Scheduled(fixedDelayString = "${payments.refunds.interval-ms:2000}")
        void run() {
            try {
                int issued = refunds.issuePending();
                if (issued > 0) {
                    log.info("Refund worker issued {} refund(s)", issued);
                }
            } catch (RuntimeException e) {
                log.warn("Refund run failed, it will run again: {}", e.toString());
            }
        }
    }
}
