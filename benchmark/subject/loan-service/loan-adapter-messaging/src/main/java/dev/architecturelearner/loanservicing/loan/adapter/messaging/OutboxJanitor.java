package dev.architecturelearner.loanservicing.loan.adapter.messaging;

import org.slf4j.Logger;
import org.slf4j.LoggerFactory;
import org.springframework.scheduling.annotation.Scheduled;

import java.time.Clock;
import java.time.Duration;

/** Deletes published outbox rows once they are older than the retention (7 days). */
public class OutboxJanitor {

    static final Duration RETENTION = Duration.ofDays(7);

    private static final Logger log = LoggerFactory.getLogger(OutboxJanitor.class);

    private final OutboxSource source;
    private final Clock clock;

    public OutboxJanitor(OutboxSource source, Clock clock) {
        this.source = source;
        this.clock = clock;
    }

    @Scheduled(fixedDelayString = "${loan.outbox.janitor.interval-ms:3600000}")
    public int purge() {
        int deleted = source.deletePublishedBefore(clock.instant().minus(RETENTION));
        if (deleted > 0) {
            log.info("Deleted {} published outbox row(s)", deleted);
        }
        return deleted;
    }
}
