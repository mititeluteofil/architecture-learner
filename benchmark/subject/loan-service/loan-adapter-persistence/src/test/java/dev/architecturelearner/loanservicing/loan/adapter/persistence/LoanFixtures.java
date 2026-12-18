package dev.architecturelearner.loanservicing.loan.adapter.persistence;

import dev.architecturelearner.loanservicing.loan.domain.model.BorrowerId;
import dev.architecturelearner.loanservicing.loan.domain.model.Installment;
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

/** Loans in each of the five states, built only through the domain's own commands. */
final class LoanFixtures {

    static final Currency EUR = Currency.getInstance("EUR");
    static final LocalDate ACTIVE_SINCE = LocalDate.of(2024, 1, 1);

    private LoanFixtures() {}

    static Money eur(String amount) {
        return new Money(new BigDecimal(amount), EUR);
    }

    static Loan draft() {
        return Loan.originate(LoanId.newId(), new BorrowerId(UUID.randomUUID()), eur("1000.00"),
                InterestRate.ofPercent("7.25"), new Term(3), LocalDate.of(2024, 2, 1));
    }

    static Loan active() {
        Loan loan = draft();
        loan.activate(ACTIVE_SINCE);
        return loan;
    }

    /** 33 days past due on the first installment. */
    static Loan delinquent() {
        Loan loan = active();
        loan.evaluateDelinquency(LocalDate.of(2024, 3, 5), DelinquencyPolicy.standard());
        return loan;
    }

    static Loan paidInFull() {
        Loan loan = active();
        loan.applyPayment(PaymentId.newId(), loan.schedule().totalOutstanding(), LocalDate.of(2024, 1, 15));
        return loan;
    }

    static Loan closed() {
        Loan loan = paidInFull();
        loan.close(LocalDate.of(2024, 1, 20));
        return loan;
    }

    /** Delinquent, then the first installment is paid and the next evaluation cures it. */
    static Loan cured() {
        Loan loan = delinquent();
        Installment first = loan.schedule().installments().get(0);
        loan.applyPayment(PaymentId.newId(), first.principalDue().plus(first.interestDue()),
                LocalDate.of(2024, 3, 5));
        loan.evaluateDelinquency(LocalDate.of(2024, 3, 5), DelinquencyPolicy.standard());
        return loan;
    }
}
