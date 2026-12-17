package dev.architecturelearner.loanservicing.payments.domain.saga;

import java.time.Duration;

/** How long to wait for loan-service and how often to ask again (ADR-0023: 5 minutes, at most 3 resends). */
public record SagaPolicy(Duration timeout, int maxResends) {

    public static final SagaPolicy DEFAULT = new SagaPolicy(Duration.ofMinutes(5), 3);

    public SagaPolicy {
        if (timeout.isNegative() || timeout.isZero()) {
            throw new IllegalArgumentException("timeout must be positive");
        }
        if (maxResends < 0) {
            throw new IllegalArgumentException("maxResends must not be negative");
        }
    }
}
