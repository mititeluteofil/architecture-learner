package dev.architecturelearner.loanservicing.loan.domain.model;

import java.security.SecureRandom;
import java.util.Objects;
import java.util.UUID;

/** Loan identity: a UUID version 7 only (ADR-0002). */
public record LoanId(UUID value) {

    private static final SecureRandom RANDOM = new SecureRandom();

    public LoanId {
        Objects.requireNonNull(value, "value");
        if (value.version() != 7) {
            throw new IllegalArgumentException("LoanId must be a UUID v7 but was v" + value.version());
        }
    }

    public static LoanId newId() {
        long millis = System.currentTimeMillis();
        long msb = (millis << 16) | 0x7000L | (RANDOM.nextLong() & 0x0FFFL);
        long lsb = (RANDOM.nextLong() & 0x3FFFFFFFFFFFFFFFL) | 0x8000000000000000L;
        return new LoanId(new UUID(msb, lsb));
    }

    @Override
    public String toString() {
        return value.toString();
    }
}
