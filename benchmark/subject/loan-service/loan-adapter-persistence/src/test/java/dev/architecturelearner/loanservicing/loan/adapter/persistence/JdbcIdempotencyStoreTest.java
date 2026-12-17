package dev.architecturelearner.loanservicing.loan.adapter.persistence;

import org.junit.jupiter.api.BeforeEach;
import org.junit.jupiter.api.Test;

import java.time.Clock;
import java.time.Duration;
import java.time.Instant;
import java.time.ZoneOffset;

import static dev.architecturelearner.loanservicing.loan.adapter.persistence.PostgresTestSupport.JDBC;
import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

class JdbcIdempotencyStoreTest {

    private static final Instant T0 = Instant.parse("2030-01-01T10:00:00Z");

    @BeforeEach
    void clean() {
        PostgresTestSupport.emptyTables();
    }

    private JdbcIdempotencyStore storeAt(Instant now) {
        return new JdbcIdempotencyStore(JDBC, Clock.fixed(now, ZoneOffset.UTC));
    }

    @Test
    void savesAndFindsAnEntry() {
        storeAt(T0).save("k1", new JdbcIdempotencyStore.Stored("hash", 201, "{\"id\":\"x\"}"));

        var found = storeAt(T0.plus(Duration.ofHours(1))).find("k1");

        assertThat(found).hasValueSatisfying(stored -> {
            assertThat(stored.requestHash()).isEqualTo("hash");
            assertThat(stored.responseStatus()).isEqualTo(201);
            assertThat(stored.responseBodyJson()).contains("\"id\"");
        });
        assertThat(storeAt(T0).find("other")).isEmpty();
    }

    @Test
    void anEntryExpiresAfter24Hours() {
        storeAt(T0).save("k1", new JdbcIdempotencyStore.Stored("hash", 200, null));

        assertThat(storeAt(T0.plus(Duration.ofHours(23))).find("k1")).isPresent();
        assertThat(storeAt(T0.plus(Duration.ofHours(24)).plusSeconds(1)).find("k1")).isEmpty();
    }

    @Test
    void anExpiredKeyCanBeReused() {
        storeAt(T0).save("k1", new JdbcIdempotencyStore.Stored("old", 200, null));
        Instant later = T0.plus(Duration.ofHours(25));

        storeAt(later).save("k1", new JdbcIdempotencyStore.Stored("new", 201, "{}"));

        assertThat(storeAt(later).find("k1")).hasValueSatisfying(stored -> {
            assertThat(stored.requestHash()).isEqualTo("new");
            assertThat(stored.responseStatus()).isEqualTo(201);
        });
    }

    @Test
    void aLiveKeyCannotBeOverwritten() {
        storeAt(T0).save("k1", new JdbcIdempotencyStore.Stored("first", 200, null));

        assertThatThrownBy(() -> storeAt(T0.plusSeconds(5))
            .save("k1", new JdbcIdempotencyStore.Stored("second", 200, null)))
            .isInstanceOf(IllegalStateException.class);
        assertThat(storeAt(T0.plusSeconds(5)).find("k1").orElseThrow().requestHash()).isEqualTo("first");
    }
}
