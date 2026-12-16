package dev.architecturelearner.loanservicing.loan.adapter.web;

import dev.architecturelearner.loanservicing.loan.domain.model.BorrowerId;
import dev.architecturelearner.loanservicing.loan.domain.model.InterestRate;
import dev.architecturelearner.loanservicing.loan.domain.model.Loan;
import dev.architecturelearner.loanservicing.loan.domain.model.LoanId;
import dev.architecturelearner.loanservicing.loan.domain.model.Money;
import dev.architecturelearner.loanservicing.loan.domain.model.Term;

import java.math.BigDecimal;
import java.time.LocalDate;
import java.util.Currency;
import java.util.UUID;

final class TestLoans {

    static final Currency EUR = Currency.getInstance("EUR");
    static final UUID BORROWER = UUID.fromString("0190a1b2-0000-7000-8000-000000000001");

    private TestLoans() {
    }

    static Loan draft() {
        return Loan.originate(LoanId.newId(), new BorrowerId(BORROWER), new Money(new BigDecimal("1200.00"), EUR),
                new InterestRate(new BigDecimal("6")), new Term(12), LocalDate.parse("2026-02-01"));
    }

    static Loan active() {
        Loan loan = draft();
        loan.activate(LocalDate.parse("2026-01-15"));
        return loan;
    }

    static String originateBody() {
        return """
                {"borrowerId":"%s","principal":{"amount":"1200.00","currency":"EUR"},
                 "annualRatePercent":6,"termMonths":12,"firstDueDate":"2026-02-01"}""".formatted(BORROWER);
    }
}
