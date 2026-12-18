package dev.architecturelearner.loanservicing.payments.domain.model;

import dev.architecturelearner.loanservicing.payments.domain.error.InvalidPayment;

import java.time.LocalDate;
import java.util.Objects;
import java.util.Optional;

/**
 * Money received for a loan. {@code applied} and {@code excess} are set from the loan's reply; {@code rejection}
 * when the loan refused it. Where the allocation stands is the saga's business, not the payment's.
 */
public record Payment(PaymentId id, LoanId loanId, Money amount, LocalDate receivedOn, Money applied, Money excess,
                      RejectionReason rejection) {

    public Payment {
        Objects.requireNonNull(id, "id");
        Objects.requireNonNull(loanId, "loanId");
        Objects.requireNonNull(amount, "amount");
        Objects.requireNonNull(receivedOn, "receivedOn");
    }

    public static Payment receive(PaymentId id, LoanId loanId, Money amount, LocalDate receivedOn) {
        if (!amount.isPositive()) {
            throw new InvalidPayment("A payment must be positive");
        }
        return new Payment(id, loanId, amount, receivedOn, null, null, null);
    }

    public Payment withApplication(Money applied, Money excess) {
        return new Payment(id, loanId, amount, receivedOn, applied, excess, null);
    }

    public Payment withRejection(RejectionReason reason) {
        return new Payment(id, loanId, amount, receivedOn, null, null, reason);
    }

    public Optional<Money> appliedAmount() {
        return Optional.ofNullable(applied);
    }

    public Optional<Money> excessAmount() {
        return Optional.ofNullable(excess);
    }

    /** What a refund of this payment returns: the excess, or the whole amount if the loan took nothing. */
    public Money refundAmount(RefundReason reason) {
        return switch (reason) {
            case EXCESS -> excess == null ? Money.zero(amount.currency()) : excess;
            case REJECTED -> amount;
        };
    }
}
