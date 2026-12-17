package dev.architecturelearner.loanservicing.loan.adapter.messaging;

import org.junit.jupiter.api.Test;

import java.time.Clock;
import java.time.Duration;
import java.time.Instant;
import java.time.ZoneOffset;
import java.util.List;
import java.util.UUID;

import static org.assertj.core.api.Assertions.assertThat;

class OutboxJanitorTest {

    private static final Instant NOW = Instant.parse("2030-02-01T00:00:00Z");

    @Test
    void deletesOnlyPublishedRowsOlderThanSevenDays() {
        InMemoryOutbox outbox = new InMemoryOutbox();
        var oldPublished = outbox.add(UUID.randomUUID(), "loan.LoanOriginated.v1", "{}", NOW.minus(Duration.ofDays(20)));
        oldPublished.publishedAt = NOW.minus(Duration.ofDays(8));
        var recentPublished = outbox.add(UUID.randomUUID(), "loan.LoanOriginated.v1", "{}", NOW.minus(Duration.ofDays(3)));
        recentPublished.publishedAt = NOW.minus(Duration.ofDays(6));
        var oldUnpublished = outbox.add(UUID.randomUUID(), "loan.LoanOriginated.v1", "{}", NOW.minus(Duration.ofDays(20)));

        int deleted = new OutboxJanitor(outbox, Clock.fixed(NOW, ZoneOffset.UTC)).purge();

        assertThat(deleted).isEqualTo(1);
        assertThat(outbox.rows).containsExactlyInAnyOrder(recentPublished, oldUnpublished);
        assertThat(List.of(oldPublished)).doesNotContainAnyElementsOf(outbox.rows);
    }
}
