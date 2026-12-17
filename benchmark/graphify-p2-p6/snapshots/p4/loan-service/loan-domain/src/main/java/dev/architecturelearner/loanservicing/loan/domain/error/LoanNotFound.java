package dev.architecturelearner.loanservicing.loan.domain.error;

public final class LoanNotFound extends DomainException {
    public LoanNotFound(String message) {
        super(message);
    }

    @Override
    public String code() {
        return "loan-not-found";
    }
}
