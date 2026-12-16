package dev.architecturelearner.loanservicing.loan.adapter.web;

import dev.architecturelearner.loanservicing.loan.adapter.web.generated.model.AllocationResponse;
import dev.architecturelearner.loanservicing.loan.adapter.web.generated.model.DelinquencyRunRequest;
import dev.architecturelearner.loanservicing.loan.adapter.web.generated.model.InstallmentResponse;
import dev.architecturelearner.loanservicing.loan.adapter.web.generated.model.LoanResponse;
import dev.architecturelearner.loanservicing.loan.adapter.web.generated.model.OriginateLoanRequest;
import dev.architecturelearner.loanservicing.loan.adapter.web.generated.model.PaymentRequest;
import dev.architecturelearner.loanservicing.loan.adapter.web.generated.model.PaymentResponse;
import dev.architecturelearner.loanservicing.loan.adapter.web.generated.model.ScheduleResponse;
import dev.architecturelearner.loanservicing.loan.application.port.in.ApplyPayment;
import dev.architecturelearner.loanservicing.loan.application.port.in.EvaluateDelinquency;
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
import dev.architecturelearner.loanservicing.loan.domain.model.Money;
import dev.architecturelearner.loanservicing.loan.domain.model.PaidInFull;
import dev.architecturelearner.loanservicing.loan.domain.model.PaymentApplication;
import dev.architecturelearner.loanservicing.loan.domain.model.PaymentId;
import dev.architecturelearner.loanservicing.loan.domain.model.Term;
import org.springframework.stereotype.Component;

import java.math.BigDecimal;
import java.util.Currency;
import java.util.UUID;

/**
 * Turns generated DTOs into commands and domain objects into DTOs. Generated types never go past this class.
 * Domain constructors reject bad input: {@code IllegalArgumentException} (400) or {@code InvalidAmount} (422).
 */
@Component
public class LoanDtoMapper {

    public OriginateLoan.Command toCommand(OriginateLoanRequest request) {
        return new OriginateLoan.Command(
                new BorrowerId(request.getBorrowerId()),
                toMoney(request.getPrincipal()),
                new InterestRate(request.getAnnualRatePercent()),
                new Term(request.getTermMonths()),
                request.getFirstDueDate());
    }

    /** The server generates the payment id. */
    public ApplyPayment.Command toCommand(UUID loanId, PaymentRequest request) {
        return new ApplyPayment.Command(toLoanId(loanId), new PaymentId(UUID.randomUUID()),
                toMoney(request.getAmount()), request.getReceivedOn());
    }

    public EvaluateDelinquency.Command toCommand(DelinquencyRunRequest request) {
        return new EvaluateDelinquency.Command(toLoanId(request.getLoanId()));
    }

    /** Throws {@code IllegalArgumentException} unless the id is a UUID v7 (ADR-0002). */
    public LoanId toLoanId(UUID id) {
        return new LoanId(id);
    }

    public Money toMoney(dev.architecturelearner.loanservicing.loan.adapter.web.generated.model.Money dto) {
        return new Money(new BigDecimal(dto.getAmount()), Currency.getInstance(dto.getCurrency()));
    }

    public dev.architecturelearner.loanservicing.loan.adapter.web.generated.model.Money toDto(Money money) {
        return new dev.architecturelearner.loanservicing.loan.adapter.web.generated.model.Money(
                money.amount().toPlainString(), money.currency().getCurrencyCode());
    }

    public LoanResponse toResponse(Loan loan) {
        return new LoanResponse(loan.id().value(), loan.borrower().value(), toDto(loan.principal()),
                loan.rate().annualPercent(), loan.term().months(), toState(loan), toDto(loan.outstanding()));
    }

    public ScheduleResponse toScheduleResponse(Loan loan) {
        ScheduleResponse response = new ScheduleResponse();
        response.setLoanId(loan.id().value());
        loan.schedule().installments().forEach(i -> response.addInstallmentsItem(toResponse(i)));
        return response;
    }

    public PaymentResponse toResponse(PaymentApplication payment) {
        PaymentResponse response = new PaymentResponse();
        response.setPaymentId(payment.paymentId().value());
        response.setApplied(toDto(payment.applied()));
        response.setExcess(toDto(payment.excess()));
        payment.lines().forEach(line -> response.addAllocationsItem(toResponse(line)));
        return response;
    }

    private InstallmentResponse toResponse(Installment i) {
        return new InstallmentResponse(i.number(), i.dueDate(), toDto(i.principalDue()), toDto(i.interestDue()),
                toDto(i.principalPaid()), toDto(i.interestPaid()), i.isSettled());
    }

    private AllocationResponse toResponse(InstallmentAllocation line) {
        return new AllocationResponse(line.installmentNumber(), toDto(line.interest()), toDto(line.principal()));
    }

    private LoanResponse.StateEnum toState(Loan loan) {
        return switch (loan.state()) {
            case Draft d -> LoanResponse.StateEnum.DRAFT;
            case Active a -> LoanResponse.StateEnum.ACTIVE;
            case Delinquent d -> LoanResponse.StateEnum.DELINQUENT;
            case PaidInFull p -> LoanResponse.StateEnum.PAID_IN_FULL;
            case Closed c -> LoanResponse.StateEnum.CLOSED;
        };
    }
}
