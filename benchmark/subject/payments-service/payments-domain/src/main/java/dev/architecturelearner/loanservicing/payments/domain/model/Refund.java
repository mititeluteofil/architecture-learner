package dev.architecturelearner.loanservicing.payments.domain.model;

import java.nio.charset.StandardCharsets;
import java.time.Instant;
import java.util.Objects;
import java.util.UUID;

/** Money going back to the payer. A separate step with its own attempts, so it can fail and be retried. */
public record Refund(RefundId id, PaymentId paymentId, SagaId sagaId, Money amount, RefundCause cause,
                     RefundStatus status, int attempts, String lastError, Instant createdAt, Instant issuedAt) {
    public Refund {
        Objects.requireNonNull(id, "id");
        Objects.requireNonNull(paymentId, "paymentId");
        Objects.requireNonNull(sagaId, "sagaId");
        Objects.requireNonNull(amount, "amount");
        Objects.requireNonNull(cause, "cause");
        Objects.requireNonNull(status, "status");
        Objects.requireNonNull(createdAt, "createdAt");
    }

    /** A saga has at most one refund, so its id is derived from the saga id: asking twice yields the same refund. */
    public static RefundId idFor(SagaId sagaId) {
        return new RefundId(UUID.nameUUIDFromBytes(("refund:" + sagaId).getBytes(StandardCharsets.UTF_8)));
    }

    public static Refund pending(PaymentId paymentId, SagaId sagaId, Money amount, RefundCause cause, Instant now) {
        return new Refund(idFor(sagaId), paymentId, sagaId, amount, cause, RefundStatus.PENDING, 0, null, now, null);
    }
}
