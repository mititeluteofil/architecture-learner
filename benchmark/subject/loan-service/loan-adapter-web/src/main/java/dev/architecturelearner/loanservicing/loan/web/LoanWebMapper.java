package dev.architecturelearner.loanservicing.loan.web;

import dev.architecturelearner.loanservicing.loan.application.port.in.ApplyPayment;
import dev.architecturelearner.loanservicing.loan.application.port.in.OriginateLoan;
import dev.architecturelearner.loanservicing.loan.domain.model.Active;
import dev.architecturelearner.loanservicing.loan.domain.model.BorrowerId;
import dev.architecturelearner.loanservicing.loan.domain.model.Closed;
import dev.architecturelearner.loanservicing.loan.domain.model.Delinquent;
import dev.architecturelearner.loanservicing.loan.domain.model.Draft;
import dev.architecturelearner.loanservicing.loan.domain.model.Installment;
import dev.architecturelearner.loanservicing.loan.domain.model.InstallmentAllocation;
import dev.architecturelearner.loanservicing.loan.domain.model.InterestRate;
import dev.architecturelearner.loanservicing.loan.domain.model.Loan;
import dev.architecturelearner.loanservicing.loan.domain.model.LoanId;
import dev.architecturelearner.loanservicing.loan.domain.model.LoanState;
import dev.architecturelearner.loanservicing.loan.domain.model.Money;
import dev.architecturelearner.loanservicing.loan.domain.model.PaidInFull;
import dev.architecturelearner.loanservicing.loan.domain.model.PaymentApplication;
import dev.architecturelearner.loanservicing.loan.domain.model.PaymentId;
import dev.architecturelearner.loanservicing.loan.domain.model.Term;
import dev.architecturelearner.loanservicing.loan.web.model.ApplyPaymentRequestDto;
import dev.architecturelearner.loanservicing.loan.web.model.InstallmentDto;
import dev.architecturelearner.loanservicing.loan.web.model.LoanDto;
import dev.architecturelearner.loanservicing.loan.web.model.LoanScheduleDto;
import dev.architecturelearner.loanservicing.loan.web.model.MoneyDto;
import dev.architecturelearner.loanservicing.loan.web.model.OriginateLoanRequestDto;
import dev.architecturelearner.loanservicing.loan.web.model.PaymentAllocationDto;
import dev.architecturelearner.loanservicing.loan.web.model.PaymentResultDto;

import java.math.BigDecimal;
import java.util.Currency;
import java.util.UUID;

/** DTO to command and domain to DTO. Generated DTOs never leave this adapter (ADR-0013). */
public final class LoanWebMapper {

    public OriginateLoan.Command toCommand(OriginateLoanRequestDto dto) {
        return new OriginateLoan.Command(
            new BorrowerId(dto.getBorrowerId()),
            toMoney(dto.getPrincipal()),
            new InterestRate(dto.getAnnualInterestRatePercent()),
            new Term(dto.getTermMonths()),
            dto.getFirstDueDate());
    }

    public ApplyPayment.Command toCommand(LoanId loanId, PaymentId paymentId, ApplyPaymentRequestDto dto) {
        return new ApplyPayment.Command(loanId, paymentId, toMoney(dto.getAmount()));
    }

    public PaymentId newPaymentId() {
        return new PaymentId(UUID.randomUUID());
    }

    public Money toMoney(MoneyDto dto) {
        return new Money(new BigDecimal(dto.getAmount()), Currency.getInstance(dto.getCurrency()));
    }

    /** Amounts are re-scaled to the currency's fraction digits: "1250.00", not "1250". */
    public MoneyDto toDto(Money money) {
        int digits = money.currency().getDefaultFractionDigits();
        return new MoneyDto(money.amount().setScale(digits).toPlainString(), money.currency().getCurrencyCode());
    }

    public LoanDto toDto(Loan loan) {
        return new LoanDto(loan.id().value(), loan.borrower().value(), toDto(loan.principal()),
            loan.rate().annualPercent(), loan.term().months(), toDto(loan.state()),
            toDto(loan.outstandingBalance()));
    }

    public LoanScheduleDto toScheduleDto(Loan loan) {
        return new LoanScheduleDto(loan.id().value(),
            loan.schedule().installments().stream().map(this::toDto).toList());
    }

    public PaymentResultDto toDto(PaymentApplication application) {
        return new PaymentResultDto(application.paymentId().value(), toDto(application.applied()),
            toDto(application.excess()), application.lines().stream().map(this::toDto).toList());
    }

    private InstallmentDto toDto(Installment i) {
        return new InstallmentDto(i.number(), i.dueDate(), toDto(i.principalDue()), toDto(i.interestDue()),
            toDto(i.principalPaid()), toDto(i.interestPaid()));
    }

    private PaymentAllocationDto toDto(InstallmentAllocation a) {
        return new PaymentAllocationDto(a.installmentNumber(), toDto(a.interest()), toDto(a.principal()));
    }

    private LoanDto.StateEnum toDto(LoanState state) {
        return switch (state) {
            case Draft d -> LoanDto.StateEnum.DRAFT;
            case Active a -> LoanDto.StateEnum.ACTIVE;
            case Delinquent d -> LoanDto.StateEnum.DELINQUENT;
            case PaidInFull p -> LoanDto.StateEnum.PAID_IN_FULL;
            case Closed c -> LoanDto.StateEnum.CLOSED;
        };
    }
}
