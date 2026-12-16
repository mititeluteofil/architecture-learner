package dev.architecturelearner.loanservicing.loan.application.port.in;

import dev.architecturelearner.loanservicing.loan.domain.model.BorrowerId;
import dev.architecturelearner.loanservicing.loan.domain.model.InterestRate;
import dev.architecturelearner.loanservicing.loan.domain.model.LoanId;
import dev.architecturelearner.loanservicing.loan.domain.model.Money;
import dev.architecturelearner.loanservicing.loan.domain.model.Term;

import java.time.LocalDate;

public interface OriginateLoan {

    record Command(BorrowerId borrower, Money principal, InterestRate rate, Term term, LocalDate firstDue) {}

    LoanId originate(Command command);
}
