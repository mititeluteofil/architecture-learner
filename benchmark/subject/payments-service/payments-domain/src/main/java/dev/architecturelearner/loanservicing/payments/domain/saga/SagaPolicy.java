package dev.architecturelearner.loanservicing.payments.domain.saga;

import java.time.Duration;
import java.util.Objects;

/** ADR-0023: wait {@code timeout} for a reply, resend at most {@code maxResends} times, then fail. */
public record SagaPolicy(Duration timeout, int maxResends) {

    public SagaPolicy {
        Objects.requireNonNull(timeout, "timeout");
        if (timeout.isNegative() || timeout.isZero()) {
            throw new IllegalArgumentException("timeout must be positive but was " + timeout);
        }
        if (maxResends < 0) {
            throw new IllegalArgumentException("maxResends must not be negative but was " + maxResends);
        }
    }

    public static SagaPolicy standard() {
        return new SagaPolicy(Duration.ofMinutes(5), 3);
    }
}
