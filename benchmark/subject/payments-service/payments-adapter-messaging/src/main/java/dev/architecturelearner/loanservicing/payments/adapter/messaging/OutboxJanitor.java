package dev.architecturelearner.loanservicing.payments.adapter.messaging;

import dev.architecturelearner.loanservicing.payments.application.port.out.OutboxStore;
import org.slf4j.Logger;
import org.slf4j.LoggerFactory;
import org.springframework.scheduling.annotation.Scheduled;

import java.time.Clock;
import java.time.Duration;
import java.time.Instant;

/** Deletes rows published more than 7 days ago (ADR-0020); the relay itself never deletes. */
public final class OutboxJanitor {

    static final Duration RETENTION = Duration.ofDays(7);

    private static final Logger LOG = LoggerFactory.getLogger(OutboxJanitor.class);

    private final OutboxStore store;
    private final Clock clock;

    public OutboxJanitor(OutboxStore store, Clock clock) {
        this.store = store;
        this.clock = clock;
    }

    @Scheduled(fixedDelayString = "${payments.outbox.janitor.interval:PT1H}", initialDelayString = "PT1M")
    public void clean() {
        try {
            Instant cutoff = clock.instant().minus(RETENTION);
            int deleted = store.deletePublishedBefore(cutoff);
            if (deleted > 0) {
                LOG.info("Deleted {} outbox rows published before {}", deleted, cutoff);
            }
        } catch (RuntimeException e) {
            LOG.warn("Outbox cleanup failed; it will be retried", e);
        }
    }
}
