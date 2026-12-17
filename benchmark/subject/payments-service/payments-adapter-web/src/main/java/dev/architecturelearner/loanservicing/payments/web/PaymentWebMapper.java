package dev.architecturelearner.loanservicing.payments.web;

import dev.architecturelearner.loanservicing.payments.application.port.in.ReceivePayment;
import dev.architecturelearner.loanservicing.payments.application.view.PaymentView;
import dev.architecturelearner.loanservicing.payments.domain.model.LoanId;
import dev.architecturelearner.loanservicing.payments.domain.model.Money;
import dev.architecturelearner.loanservicing.payments.domain.model.Refund;
import dev.architecturelearner.loanservicing.payments.domain.saga.PaymentAllocationSaga;
import dev.architecturelearner.loanservicing.payments.web.model.MoneyDto;
import dev.architecturelearner.loanservicing.payments.web.model.PaymentDto;
import dev.architecturelearner.loanservicing.payments.web.model.ReceivePaymentRequestDto;
import dev.architecturelearner.loanservicing.payments.web.model.RefundDto;

import java.math.BigDecimal;
import java.util.Currency;

public class PaymentWebMapper {

    public ReceivePayment.Command toCommand(String idempotencyKey, ReceivePaymentRequestDto dto) {
        return new ReceivePayment.Command(new LoanId(dto.getLoanId()), toMoney(dto.getAmount()), dto.getReceivedOn(),
            idempotencyKey);
    }

    public Money toMoney(MoneyDto dto) {
        return new Money(new BigDecimal(dto.getAmount()), Currency.getInstance(dto.getCurrency()));
    }

    /** Amounts are re-scaled to the currency's fraction digits: "150.00", not "150". */
    public MoneyDto toDto(Money money) {
        int digits = money.currency().getDefaultFractionDigits();
        return new MoneyDto(money.amount().setScale(digits).toPlainString(), money.currency().getCurrencyCode());
    }

    public PaymentDto toDto(PaymentView view) {
        PaymentAllocationSaga saga = view.saga();
        PaymentDto dto = new PaymentDto(view.payment().id().value(), view.payment().loanId().value(),
            toDto(view.payment().amount()), view.payment().receivedOn(),
            PaymentDto.StatusEnum.valueOf(saga.state().code()), view.refunds().stream().map(this::toDto).toList());
        if (saga.applied() != null) {
            dto.setApplied(toDto(saga.applied()));
        }
        if (saga.excess() != null) {
            dto.setExcess(toDto(saga.excess()));
        }
        if (saga.rejection() != null) {
            dto.setRejectionReason(PaymentDto.RejectionReasonEnum.valueOf(saga.rejection().name()));
        }
        dto.setFailureReason(saga.failure());
        return dto;
    }

    private RefundDto toDto(Refund refund) {
        return new RefundDto(refund.id().value(), toDto(refund.amount()),
            RefundDto.CauseEnum.valueOf(refund.cause().name()), RefundDto.StatusEnum.valueOf(refund.status().name()));
    }
}
