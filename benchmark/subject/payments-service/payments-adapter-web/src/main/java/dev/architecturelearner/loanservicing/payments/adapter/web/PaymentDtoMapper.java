package dev.architecturelearner.loanservicing.payments.adapter.web;

import dev.architecturelearner.loanservicing.payments.adapter.web.generated.model.PaymentRequest;
import dev.architecturelearner.loanservicing.payments.adapter.web.generated.model.PaymentResponse;
import dev.architecturelearner.loanservicing.payments.application.port.in.GetPayment.PaymentView;
import dev.architecturelearner.loanservicing.payments.application.port.in.ReceivePayment;
import dev.architecturelearner.loanservicing.payments.domain.model.Money;
import dev.architecturelearner.loanservicing.payments.domain.saga.SagaState;
import org.springframework.stereotype.Component;

import java.math.BigDecimal;
import java.util.Currency;

/**
 * Turns generated DTOs into commands and views into DTOs; generated types never go past this class. Domain
 * constructors reject bad input: {@code IllegalArgumentException} (400) or {@code InvalidPayment} (422).
 */
@Component
public class PaymentDtoMapper {

    public ReceivePayment.Command toCommand(PaymentRequest request) {
        return new ReceivePayment.Command(request.getLoanId(), toMoney(request.getAmount()), request.getReceivedOn());
    }

    public Money toMoney(dev.architecturelearner.loanservicing.payments.adapter.web.generated.model.Money dto) {
        return new Money(new BigDecimal(dto.getAmount()), Currency.getInstance(dto.getCurrency()));
    }

    public dev.architecturelearner.loanservicing.payments.adapter.web.generated.model.Money toDto(Money money) {
        return new dev.architecturelearner.loanservicing.payments.adapter.web.generated.model.Money(money.amount().toPlainString(),
                money.currency().getCurrencyCode());
    }

    public PaymentResponse toResponse(PaymentView view) {
        PaymentResponse response = new PaymentResponse(view.paymentId(), view.loanId(), toDto(view.amount()),
                view.receivedOn(), statusOf(view.state()));
        switch (view.state()) {
            case SagaState.Received received -> { }
            case SagaState.AwaitingLoan awaiting -> { }
            case SagaState.Applied applied -> response.setApplied(toDto(applied.applied()));
            case SagaState.RefundPending pending -> {
                response.setApplied(toDto(pending.applied()));
                if (pending.reason() != null) {
                    response.setReason(pending.reason().name());
                }
            }
            case SagaState.Completed completed -> {
                response.setApplied(toDto(completed.applied()));
                response.setRefunded(toDto(completed.refunded()));
            }
            case SagaState.Refunded refunded -> {
                response.setRefunded(toDto(refunded.refunded()));
                response.setReason(refunded.reason().name());
            }
            case SagaState.Failed failed -> response.setReason(failed.cause());
        }
        return response;
    }

    private static PaymentResponse.StatusEnum statusOf(SagaState state) {
        return switch (state) {
            case SagaState.Received s -> PaymentResponse.StatusEnum.RECEIVED;
            case SagaState.AwaitingLoan s -> PaymentResponse.StatusEnum.AWAITING_LOAN;
            case SagaState.Applied s -> PaymentResponse.StatusEnum.APPLIED;
            case SagaState.RefundPending s -> PaymentResponse.StatusEnum.REFUND_PENDING;
            case SagaState.Completed s -> PaymentResponse.StatusEnum.COMPLETED;
            case SagaState.Refunded s -> PaymentResponse.StatusEnum.REFUNDED;
            case SagaState.Failed s -> PaymentResponse.StatusEnum.FAILED;
        };
    }
}
