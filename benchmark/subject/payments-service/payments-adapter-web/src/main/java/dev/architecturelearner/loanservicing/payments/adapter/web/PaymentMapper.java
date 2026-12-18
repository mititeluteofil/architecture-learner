package dev.architecturelearner.loanservicing.payments.adapter.web;

import dev.architecturelearner.loanservicing.payments.adapter.web.model.MoneyDto;
import dev.architecturelearner.loanservicing.payments.adapter.web.model.PaymentDto;
import dev.architecturelearner.loanservicing.payments.adapter.web.model.PaymentStatusDto;
import dev.architecturelearner.loanservicing.payments.application.port.in.GetPayment;
import dev.architecturelearner.loanservicing.payments.domain.model.Money;
import dev.architecturelearner.loanservicing.payments.domain.model.Payment;

import java.math.BigDecimal;
import java.util.Currency;

/** DTO to domain and back. Generated DTOs stop here and never enter the application layer (ADR-0013). */
final class PaymentMapper {

    private PaymentMapper() {}

    /** An unknown currency code is an {@link IllegalArgumentException}, which the advice answers with 400. */
    static Money toMoney(MoneyDto dto) {
        return new Money(new BigDecimal(dto.getAmount()), Currency.getInstance(dto.getCurrency()));
    }

    static MoneyDto toDto(Money money) {
        return new MoneyDto(money.amount().toPlainString(), money.currency().getCurrencyCode());
    }

    static PaymentDto toDto(GetPayment.View view) {
        Payment payment = view.payment();
        PaymentDto dto = new PaymentDto(payment.id().value(), payment.loanId().value(), toDto(payment.amount()),
                payment.receivedOn(), PaymentStatusDto.fromValue(view.status().name()));
        payment.appliedAmount().ifPresent(applied -> dto.setApplied(toDto(applied)));
        if (view.refunded() != null) {
            dto.setRefunded(toDto(view.refunded()));
        }
        if (payment.rejection() != null) {
            dto.setRejectionReason(PaymentDto.RejectionReasonEnum.fromValue(payment.rejection().name()));
        }
        return dto;
    }
}
