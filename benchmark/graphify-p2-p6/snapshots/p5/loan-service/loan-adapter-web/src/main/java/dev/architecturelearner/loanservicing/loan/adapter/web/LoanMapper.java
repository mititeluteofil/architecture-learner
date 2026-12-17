package dev.architecturelearner.loanservicing.loan.adapter.web;

import dev.architecturelearner.loanservicing.loan.adapter.web.model.InstallmentAllocationDto;
import dev.architecturelearner.loanservicing.loan.adapter.web.model.InstallmentDto;
import dev.architecturelearner.loanservicing.loan.adapter.web.model.LoanDto;
import dev.architecturelearner.loanservicing.loan.adapter.web.model.LoanScheduleDto;
import dev.architecturelearner.loanservicing.loan.adapter.web.model.LoanStateDto;
import dev.architecturelearner.loanservicing.loan.adapter.web.model.MoneyDto;
import dev.architecturelearner.loanservicing.loan.adapter.web.model.OriginateLoanRequestDto;
import dev.architecturelearner.loanservicing.loan.adapter.web.model.PaymentResultDto;
import dev.architecturelearner.loanservicing.loan.application.port.in.OriginateLoan;
import dev.architecturelearner.loanservicing.loan.domain.model.Active;
import dev.architecturelearner.loanservicing.loan.domain.model.BorrowerId;
import dev.architecturelearner.loanservicing.loan.domain.model.Closed;
import dev.architecturelearner.loanservicing.loan.domain.model.Delinquent;
import dev.architecturelearner.loanservicing.loan.domain.model.Draft;
import dev.architecturelearner.loanservicing.loan.domain.model.Installment;
import dev.architecturelearner.loanservicing.loan.domain.model.InterestRate;
import dev.architecturelearner.loanservicing.loan.domain.model.Loan;
import dev.architecturelearner.loanservicing.loan.domain.model.LoanId;
import dev.architecturelearner.loanservicing.loan.domain.model.LoanState;
import dev.architecturelearner.loanservicing.loan.domain.model.Money;
import dev.architecturelearner.loanservicing.loan.domain.model.PaidInFull;
import dev.architecturelearner.loanservicing.loan.domain.model.PaymentApplication;
import dev.architecturelearner.loanservicing.loan.domain.model.Term;

import java.math.BigDecimal;
import java.util.Currency;
import java.util.UUID;

/** DTO to domain and back. Generated DTOs stop here and never enter the application layer (ADR-0013). */
final class LoanMapper {

    private LoanMapper() {
    }

    /** A non-v7 id is rejected by {@link LoanId} with an {@link IllegalArgumentException} (mapped to 400). */
    static LoanId loanId(UUID id) {
        return new LoanId(id);
    }

    static OriginateLoan.Command toCommand(OriginateLoanRequestDto request) {
        return new OriginateLoan.Command(
                new BorrowerId(request.getBorrowerId()),
                toMoney(request.getPrincipal()),
                new InterestRate(new BigDecimal(request.getAnnualInterestRatePercent())),
                new Term(request.getTermMonths()),
                request.getFirstDueDate());
    }

    /** An unknown currency code is an {@link IllegalArgumentException} (400); a bad amount is 422 from the domain. */
    static Money toMoney(MoneyDto dto) {
        return new Money(new BigDecimal(dto.getAmount()), Currency.getInstance(dto.getCurrency()));
    }

    static MoneyDto toDto(Money money) {
        return new MoneyDto(money.amount().toPlainString(), money.currency().getCurrencyCode());
    }

    static LoanDto toDto(Loan loan) {
        LoanDto dto = new LoanDto(loan.id().value(), loan.borrower().value(), stateOf(loan.state()),
                toDto(loan.principal()), toDto(loan.outstanding()),
                loan.rate().annualPercent().toPlainString(), loan.term().months());
        if (loan.state() instanceof Delinquent delinquent) {
            dto.setDaysPastDue(delinquent.daysPastDue());
        }
        return dto;
    }

    static LoanScheduleDto toScheduleDto(Loan loan) {
        LoanScheduleDto dto = new LoanScheduleDto();
        dto.setLoanId(loan.id().value());
        loan.schedule().installments().forEach(i -> dto.addInstallmentsItem(toDto(i)));
        return dto;
    }

    static PaymentResultDto toDto(PaymentApplication payment) {
        PaymentResultDto dto = new PaymentResultDto();
        dto.setPaymentId(payment.paymentId().value());
        dto.setApplied(toDto(payment.applied()));
        dto.setExcess(toDto(payment.excess()));
        payment.lines().forEach(line -> dto.addLinesItem(new InstallmentAllocationDto(
                line.installmentNumber(), toDto(line.interest()), toDto(line.principal()))));
        return dto;
    }

    private static InstallmentDto toDto(Installment i) {
        return new InstallmentDto(i.number(), i.dueDate(), toDto(i.principalDue()), toDto(i.interestDue()),
                toDto(i.principalPaid()), toDto(i.interestPaid()), i.isSettled());
    }

    private static LoanStateDto stateOf(LoanState state) {
        return switch (state) {
            case Draft d -> LoanStateDto.DRAFT;
            case Active a -> LoanStateDto.ACTIVE;
            case Delinquent d -> LoanStateDto.DELINQUENT;
            case PaidInFull p -> LoanStateDto.PAID_IN_FULL;
            case Closed c -> LoanStateDto.CLOSED;
        };
    }
}
