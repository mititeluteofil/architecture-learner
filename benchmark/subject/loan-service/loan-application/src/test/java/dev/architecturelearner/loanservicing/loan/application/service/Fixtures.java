package dev.architecturelearner.loanservicing.loan.application.service;

import dev.architecturelearner.loanservicing.loan.application.port.in.OriginateLoan;
import dev.architecturelearner.loanservicing.loan.application.testing.InMemoryLoanRepository;
import dev.architecturelearner.loanservicing.loan.domain.model.BorrowerId;
import dev.architecturelearner.loanservicing.loan.domain.model.InterestRate;
import dev.architecturelearner.loanservicing.loan.domain.model.Loan;
import dev.architecturelearner.loanservicing.loan.domain.model.Money;
import dev.architecturelearner.loanservicing.loan.domain.model.PaymentId;
import dev.architecturelearner.loanservicing.loan.domain.model.Term;

import java.math.BigDecimal;
import java.time.LocalDate;
import java.util.Currency;
import java.util.UUID;

final class Fixtures {

    static final Currency EUR = Currency.getInstance("EUR");
    static final Currency USD = Currency.getInstance("USD");
    static final LocalDate TODAY = LocalDate.of(2025, 1, 10);
    static final LocalDate FIRST_DUE = LocalDate.of(2025, 2, 10);

    private Fixtures() {
    }

    static Money eur(String amount) {
        return new Money(new BigDecimal(amount), EUR);
    }

    static PaymentId paymentId() {
        return new PaymentId(UUID.randomUUID());
    }

    /** 100.00 EUR at 0% over 4 months (installments of 25.00), first due {@link #FIRST_DUE}. */
    static OriginateLoan.Command originateCommand() {
        return new OriginateLoan.Command(new BorrowerId(UUID.randomUUID()), eur("100.00"),
                new InterestRate(BigDecimal.ZERO), new Term(4), FIRST_DUE);
    }

    /** Stores a loan directly (draft or activated) with its creation events already pulled. */
    static Loan stored(InMemoryLoanRepository repository, boolean activated) {
        OriginateLoan.Command c = originateCommand();
        Loan loan = Loan.originate(dev.architecturelearner.loanservicing.loan.domain.model.LoanId.newId(),
                c.borrower(), c.principal(), c.rate(), c.term(), c.firstDue());
        if (activated) {
            loan.activate(TODAY);
        }
        loan.pullEvents();
        repository.save(loan);
        return loan;
    }
}
