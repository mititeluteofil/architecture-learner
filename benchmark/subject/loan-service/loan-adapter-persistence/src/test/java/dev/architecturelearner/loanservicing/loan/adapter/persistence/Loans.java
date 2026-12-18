package dev.architecturelearner.loanservicing.loan.adapter.persistence;

import dev.architecturelearner.loanservicing.loan.domain.model.BorrowerId;
import dev.architecturelearner.loanservicing.loan.domain.model.InterestRate;
import dev.architecturelearner.loanservicing.loan.domain.model.Loan;
import dev.architecturelearner.loanservicing.loan.domain.model.LoanId;
import dev.architecturelearner.loanservicing.loan.domain.model.Money;
import dev.architecturelearner.loanservicing.loan.domain.model.PaymentId;
import dev.architecturelearner.loanservicing.loan.domain.model.Term;
import dev.architecturelearner.loanservicing.loan.domain.service.DelinquencyPolicy;

import java.math.BigDecimal;
import java.time.LocalDate;
import java.util.Currency;
import java.util.UUID;

/** Loans in each lifecycle state, built only through the domain's own commands. */
final class Loans {

    static final Currency EUR = Currency.getInstance("EUR");
    static final LocalDate FIRST_DUE = LocalDate.of(2025, 2, 1);
    static final LocalDate ACTIVATED = LocalDate.of(2025, 1, 10);

    private Loans() {
    }

    static Money eur(String amount) {
        return new Money(new BigDecimal(amount), EUR);
    }

    static PaymentId paymentId() {
        return new PaymentId(UUID.randomUUID());
    }

    static Loan draft() {
        return draft("6");
    }

    static Loan draft(String ratePercent) {
        return Loan.originate(LoanId.newId(), new BorrowerId(UUID.randomUUID()), eur("1200.00"),
                new InterestRate(new BigDecimal(ratePercent)), new Term(12), FIRST_DUE);
    }

    static Loan active() {
        Loan loan = draft();
        loan.activate(ACTIVATED);
        return loan;
    }

    static Loan partiallyPaid() {
        Loan loan = active();
        loan.applyPayment(paymentId(), eur("100.50"), LocalDate.of(2025, 2, 1));
        return loan;
    }

    static Loan delinquent() {
        Loan loan = active();
        loan.evaluateDelinquency(LocalDate.of(2025, 4, 1), DelinquencyPolicy.standard());
        return loan;
    }

    static Loan paidInFull() {
        Loan loan = active();
        loan.applyPayment(paymentId(), eur("5000.00"), LocalDate.of(2025, 2, 1));
        return loan;
    }

    static Loan closed() {
        Loan loan = paidInFull();
        loan.close(LocalDate.of(2025, 2, 2));
        return loan;
    }
}
