package dev.architecturelearner.loanservicing.payments.domain.model;

import dev.architecturelearner.loanservicing.payments.domain.error.InvalidPayment;

import java.time.LocalDate;
import java.util.Objects;
import java.util.UUID;

/** Money received for a loan. The amount must be positive; what happens to it is the saga's business. */
public record Payment(PaymentId id, UUID loanId, Money amount, LocalDate receivedOn) {

    public Payment {
        Objects.requireNonNull(id, "id");
        Objects.requireNonNull(loanId, "loanId");
        Objects.requireNonNull(amount, "amount");
        Objects.requireNonNull(receivedOn, "receivedOn");
        if (!amount.isPositive()) {
            throw new InvalidPayment("Payment must be positive but was " + amount);
        }
    }

    public static Payment receive(UUID loanId, Money amount, LocalDate receivedOn) {
        return new Payment(PaymentId.newId(), loanId, amount, receivedOn);
    }
}
