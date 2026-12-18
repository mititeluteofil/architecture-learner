package dev.architecturelearner.loanservicing.loan.domain.event;

import dev.architecturelearner.loanservicing.loan.domain.model.BorrowerId;
import dev.architecturelearner.loanservicing.loan.domain.model.InterestRate;
import dev.architecturelearner.loanservicing.loan.domain.model.LoanId;
import dev.architecturelearner.loanservicing.loan.domain.model.Money;
import dev.architecturelearner.loanservicing.loan.domain.model.Term;

import java.time.LocalDate;

public record LoanOriginated(LoanId loanId, BorrowerId borrower, Money principal, InterestRate rate, Term term,
                             LocalDate firstDue) implements LoanEvent {}
