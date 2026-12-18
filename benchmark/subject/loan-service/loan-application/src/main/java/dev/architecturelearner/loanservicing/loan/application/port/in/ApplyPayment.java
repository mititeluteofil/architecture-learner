package dev.architecturelearner.loanservicing.loan.application.port.in;

import dev.architecturelearner.loanservicing.loan.domain.model.LoanId;
import dev.architecturelearner.loanservicing.loan.domain.model.Money;
import dev.architecturelearner.loanservicing.loan.domain.model.PaymentApplication;
import dev.architecturelearner.loanservicing.loan.domain.model.PaymentId;

import java.time.LocalDate;

public interface ApplyPayment {

    PaymentApplication handle(Command command);

    record Command(LoanId loanId, PaymentId paymentId, Money amount, LocalDate on) {
    }
}
