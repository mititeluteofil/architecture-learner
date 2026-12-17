package dev.architecturelearner.loanservicing.payments.domain.error;

public final class PaymentNotFound extends DomainException {

    public PaymentNotFound(String message) {
        super(message);
    }

    @Override
    public String code() {
        return "payment-not-found";
    }
}
