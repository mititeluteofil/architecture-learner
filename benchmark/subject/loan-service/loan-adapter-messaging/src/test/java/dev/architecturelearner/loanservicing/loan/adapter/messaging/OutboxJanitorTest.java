package dev.architecturelearner.loanservicing.loan.adapter.messaging;

import org.junit.jupiter.api.Test;

import java.time.Clock;
import java.time.Instant;
import java.time.ZoneOffset;

import static org.assertj.core.api.Assertions.assertThat;

class OutboxJanitorTest {

    @Test
    void deletesPublishedRowsOlderThanSevenDays() {
        FakeOutbox outbox = new FakeOutbox();
        outbox.deleteResult = 4;
        Instant now = Instant.parse("2026-03-10T12:00:00Z");
        OutboxJanitor janitor = new OutboxJanitor(outbox, Clock.fixed(now, ZoneOffset.UTC));

        int deleted = janitor.clean();

        assertThat(deleted).isEqualTo(4);
        assertThat(outbox.deletedBefore).isEqualTo(Instant.parse("2026-03-03T12:00:00Z"));
    }

    @Test
    void aFailureInTheScheduledRunDoesNotEscape() {
        Outbox failing = new FakeOutbox() {
            @Override
            public int deletePublishedBefore(Instant cutoff) {
                throw new IllegalStateException("db down");
            }
        };
        OutboxJanitor janitor = new OutboxJanitor(failing, Clock.systemUTC());

        janitor.scheduledClean();
    }
}
