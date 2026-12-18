package dev.architecturelearner.loanservicing.payments.domain.error;

/** A payment or an amount breaks a rule: not positive, too many decimals, unknown currency. */
public final class InvalidPayment extends PaymentsException {

    public static final String CODE = "invalid-amount";

    public InvalidPayment(String message) {
        super(message);
    }

    @Override
    public String code() {
        return CODE;
    }
}
