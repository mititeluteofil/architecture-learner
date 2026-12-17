package dev.architecturelearner.loanservicing.loan.adapter.messaging;

import dev.architecturelearner.loanservicing.loan.application.port.out.OutboxStore;
import org.junit.jupiter.api.Test;

import java.time.Clock;
import java.time.Instant;
import java.time.ZoneOffset;
import java.util.ArrayList;
import java.util.List;

import static org.assertj.core.api.Assertions.assertThat;

class OutboxJanitorTest {

    private static final Instant NOW = Instant.parse("2024-05-10T12:00:00Z");

    private final List<Instant> cutoffs = new ArrayList<>();
    private final OutboxStore store = new OutboxStore() {
        @Override public void relayBatch(int limit, BatchHandler handler) { }

        @Override
        public int deletePublishedBefore(Instant cutoff) {
            cutoffs.add(cutoff);
            return 3;
        }
    };

    @Test
    void deletesRowsPublishedMoreThanSevenDaysAgo() {
        new OutboxJanitor(store, Clock.fixed(NOW, ZoneOffset.UTC)).clean();
        assertThat(cutoffs).containsExactly(Instant.parse("2024-05-03T12:00:00Z"));
    }

    @Test
    void aFailingStoreDoesNotEscapeTheScheduler() {
        OutboxStore broken = new OutboxStore() {
            @Override public void relayBatch(int limit, BatchHandler handler) { }
            @Override public int deletePublishedBefore(Instant cutoff) { throw new IllegalStateException("db down"); }
        };
        new OutboxJanitor(broken, Clock.fixed(NOW, ZoneOffset.UTC)).clean();
    }
}
