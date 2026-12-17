package dev.architecturelearner.loanservicing.payments.domain.error;

public final class InvalidPayment extends DomainException {

    public InvalidPayment(String message) {
        super(message);
    }

    @Override
    public String code() {
        return "invalid-payment";
    }
}
