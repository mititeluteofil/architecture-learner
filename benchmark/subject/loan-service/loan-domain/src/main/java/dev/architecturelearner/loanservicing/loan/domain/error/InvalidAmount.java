package dev.architecturelearner.loanservicing.loan.domain.error;

/** An amount breaks a monetary rule (too many decimals, non-positive, overpayment). */
public final class InvalidAmount extends DomainException {

    public static final String CODE = "invalid-amount";

    public InvalidAmount(String message) {
        super(message);
    }

    @Override
    public String code() {
        return CODE;
    }
}
