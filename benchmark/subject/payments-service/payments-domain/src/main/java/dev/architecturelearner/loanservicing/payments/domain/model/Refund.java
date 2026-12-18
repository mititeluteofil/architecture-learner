package dev.architecturelearner.loanservicing.payments.domain.model;

import java.util.Objects;

/** A refund is its own step, so it can fail and be retried (ADR-0023). */
public record Refund(RefundId id, PaymentId paymentId, Money amount, RefundReason reason, Status status,
                     int attempts) {

    public enum Status { PENDING, SUCCEEDED, FAILED }

    public Refund {
        Objects.requireNonNull(id, "id");
        Objects.requireNonNull(paymentId, "paymentId");
        Objects.requireNonNull(amount, "amount");
        Objects.requireNonNull(reason, "reason");
        Objects.requireNonNull(status, "status");
    }

    public static Refund request(PaymentId paymentId, Money amount, RefundReason reason) {
        return new Refund(RefundId.newId(), paymentId, amount, reason, Status.PENDING, 0);
    }

    public Refund succeeded() {
        return new Refund(id, paymentId, amount, reason, Status.SUCCEEDED, attempts + 1);
    }

    /** One more failed attempt; stays pending while the saga still retries, {@code finalAttempt} ends it. */
    public Refund failed(boolean finalAttempt) {
        return new Refund(id, paymentId, amount, reason, finalAttempt ? Status.FAILED : Status.PENDING, attempts + 1);
    }
}
