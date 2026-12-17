package dev.architecturelearner.loanservicing.payments.bootstrap;

import dev.architecturelearner.loanservicing.payments.application.port.in.ProcessRefunds;
import dev.architecturelearner.loanservicing.payments.application.port.in.SweepSagas;
import org.slf4j.Logger;
import org.slf4j.LoggerFactory;
import org.springframework.boot.autoconfigure.condition.ConditionalOnProperty;
import org.springframework.context.annotation.Configuration;
import org.springframework.scheduling.annotation.EnableScheduling;
import org.springframework.scheduling.annotation.Scheduled;

/**
 * Drives the saga's timers (ADR-0023): the sweeper resends commands the loan did not answer, the refund worker makes
 * the refunds that are due. Switched off by {@code payments.sagas.scheduling.enabled=false}.
 */
@Configuration(proxyBeanMethods = false)
@EnableScheduling
@ConditionalOnProperty(name = "payments.sagas.scheduling.enabled", havingValue = "true", matchIfMissing = true)
public class SagaSchedulers {

    private static final Logger LOG = LoggerFactory.getLogger(SagaSchedulers.class);

    private final SweepSagas sweepSagas;
    private final ProcessRefunds processRefunds;

    SagaSchedulers(SweepSagas sweepSagas, ProcessRefunds processRefunds) {
        this.sweepSagas = sweepSagas;
        this.processRefunds = processRefunds;
    }

    @Scheduled(fixedDelayString = "${payments.sagas.sweep-interval:PT15S}")
    public void sweep() {
        try {
            sweepSagas.sweep();
        } catch (RuntimeException e) {
            LOG.warn("Saga sweep failed; it will run again", e);
        }
    }

    @Scheduled(fixedDelayString = "${payments.sagas.refund-interval:PT1S}")
    public void refund() {
        try {
            processRefunds.process();
        } catch (RuntimeException e) {
            LOG.warn("Refund run failed; it will run again", e);
        }
    }
}
