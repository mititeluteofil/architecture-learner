package dev.architecturelearner.loanservicing.payments.adapter.messaging;

import org.slf4j.Logger;
import org.slf4j.LoggerFactory;
import org.springframework.scheduling.annotation.Scheduled;
import org.springframework.stereotype.Component;

import java.time.Clock;
import java.time.Duration;
import java.time.Instant;

/** Deletes published outbox rows after 7 days; the relay itself never deletes (ADR-0020). */
@Component
public class OutboxJanitor {

    static final Duration RETENTION = Duration.ofDays(7);

    private static final Logger LOG = LoggerFactory.getLogger(OutboxJanitor.class);

    private final Outbox outbox;
    private final Clock clock;

    public OutboxJanitor(Outbox outbox, Clock clock) {
        this.outbox = outbox;
        this.clock = clock;
    }

    @Scheduled(fixedDelayString = "${payments.outbox.janitor.interval:PT1H}",
            initialDelayString = "${payments.outbox.janitor.initial-delay:PT1H}")
    void scheduledClean() {
        try {
            clean();
        } catch (RuntimeException e) {
            LOG.warn("Outbox cleanup failed: {}", e.toString());
        }
    }

    /** Deletes what was published more than 7 days ago and returns how many rows went. */
    public int clean() {
        Instant cutoff = clock.instant().minus(RETENTION);
        int deleted = outbox.deletePublishedBefore(cutoff);
        if (deleted > 0) {
            LOG.info("Deleted {} published outbox rows older than {}", deleted, cutoff);
        }
        return deleted;
    }
}
