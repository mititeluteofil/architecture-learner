package dev.architecturelearner.loanservicing.payments.domain.error;

/** The payment cannot be accepted: non-positive amount, too many decimals, a blank key. */
public final class InvalidPayment extends DomainException {
    public InvalidPayment(String message) {
        super("invalid-payment", message);
    }
}
