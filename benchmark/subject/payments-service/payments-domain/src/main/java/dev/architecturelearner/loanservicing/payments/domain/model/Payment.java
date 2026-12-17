package dev.architecturelearner.loanservicing.payments.domain.model;

import java.time.Instant;
import java.time.LocalDate;
import java.util.Objects;

/** Money received for a loan. The idempotency key and request hash make a retried POST return the same payment. */
public record Payment(PaymentId id, LoanId loanId, Money amount, LocalDate receivedOn, String idempotencyKey,
                      String requestHash, Instant createdAt) {
    public Payment {
        Objects.requireNonNull(id, "id");
        Objects.requireNonNull(loanId, "loanId");
        Objects.requireNonNull(amount, "amount");
        Objects.requireNonNull(receivedOn, "receivedOn");
        Objects.requireNonNull(idempotencyKey, "idempotencyKey");
        Objects.requireNonNull(requestHash, "requestHash");
        Objects.requireNonNull(createdAt, "createdAt");
    }
}
