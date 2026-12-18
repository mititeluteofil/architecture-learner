package dev.architecturelearner.loanservicing.payments.domain.error;

/** No payment with that id. */
public final class PaymentNotFound extends DomainException {
    public PaymentNotFound(String paymentId) {
        super("payment-not-found", "Payment not found: " + paymentId);
    }
}
