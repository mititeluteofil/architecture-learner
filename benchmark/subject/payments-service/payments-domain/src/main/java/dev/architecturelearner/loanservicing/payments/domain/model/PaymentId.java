package dev.architecturelearner.loanservicing.payments.domain.model;

import java.security.SecureRandom;
import java.util.Objects;
import java.util.UUID;

/** Payment identity: a time-ordered UUID version 7, generated with the JDK only (as {@code LoanId} in loan-service). */
public record PaymentId(UUID value) {

    private static final SecureRandom RANDOM = new SecureRandom();

    public PaymentId {
        Objects.requireNonNull(value, "value");
    }

    public static PaymentId newId() {
        long millis = System.currentTimeMillis();
        long rand = RANDOM.nextLong();
        long msb = (millis << 16) | 0x7000L | (rand & 0x0FFFL);
        long lsb = (RANDOM.nextLong() & 0x3FFFFFFFFFFFFFFFL) | 0x8000000000000000L;
        return new PaymentId(new UUID(msb, lsb));
    }

    @Override
    public String toString() {
        return value.toString();
    }
}
