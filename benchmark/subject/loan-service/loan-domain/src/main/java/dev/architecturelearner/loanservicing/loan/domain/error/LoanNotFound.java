package dev.architecturelearner.loanservicing.loan.domain.error;

public final class LoanNotFound extends DomainException {
    public LoanNotFound(String loanId) {
        super("loan-not-found", "Loan not found: " + loanId);
    }
}
