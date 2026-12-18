package dev.architecturelearner.loanservicing.loan.web.idempotency;

import org.junit.jupiter.api.Test;
import org.springframework.http.ResponseEntity;

import java.time.Clock;
import java.time.Duration;
import java.time.Instant;
import java.time.ZoneOffset;

import static org.assertj.core.api.Assertions.assertThat;

class InMemoryIdempotencyStoreTest {

    private static final class MutableClock extends Clock {
        Instant now = Instant.parse("2030-01-01T00:00:00Z");

        @Override
        public ZoneOffset getZone() {
            return ZoneOffset.UTC;
        }

        @Override
        public Clock withZone(java.time.ZoneId zone) {
            return this;
        }

        @Override
        public Instant instant() {
            return now;
        }
    }

    private final MutableClock clock = new MutableClock();
    private final InMemoryIdempotencyStore store = new InMemoryIdempotencyStore(clock);

    @Test
    void entryIsFoundBeforeExpiry() {
        store.save("k", new IdempotencyStore.Entry("h", ResponseEntity.ok().build()));
        clock.now = clock.now.plus(Duration.ofHours(24)).minusSeconds(1);

        assertThat(store.find("k")).isPresent();
    }

    @Test
    void entryExpiresAfter24Hours() {
        store.save("k", new IdempotencyStore.Entry("h", ResponseEntity.ok().build()));
        clock.now = clock.now.plus(Duration.ofHours(24));

        assertThat(store.find("k")).isEmpty();
    }
}
