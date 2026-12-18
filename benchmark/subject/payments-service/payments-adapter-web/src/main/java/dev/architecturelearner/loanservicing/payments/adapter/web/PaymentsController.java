package dev.architecturelearner.loanservicing.payments.adapter.web;

import dev.architecturelearner.loanservicing.payments.adapter.web.api.PaymentsApi;
import dev.architecturelearner.loanservicing.payments.adapter.web.model.PaymentDto;
import dev.architecturelearner.loanservicing.payments.adapter.web.model.ReceivePaymentRequestDto;
import dev.architecturelearner.loanservicing.payments.application.port.in.GetPayment;
import dev.architecturelearner.loanservicing.payments.application.port.in.ReceivePayment;
import dev.architecturelearner.loanservicing.payments.domain.model.LoanId;
import dev.architecturelearner.loanservicing.payments.domain.model.PaymentId;
import org.springframework.http.ResponseEntity;
import org.springframework.web.bind.annotation.RestController;

import java.net.URI;
import java.util.UUID;

@RestController
public class PaymentsController implements PaymentsApi {

    private final ReceivePayment receivePayment;
    private final GetPayment getPayment;
    private final IdempotentExecution idempotent;

    public PaymentsController(ReceivePayment receivePayment, GetPayment getPayment, IdempotentExecution idempotent) {
        this.receivePayment = receivePayment;
        this.getPayment = getPayment;
        this.idempotent = idempotent;
    }

    /** 202: the payment is stored and its saga started; the loan is told asynchronously (ADR-0023). */
    @Override
    public ResponseEntity<PaymentDto> receivePayment(String idempotencyKey, ReceivePaymentRequestDto request) {
        var command = new ReceivePayment.Command(new LoanId(request.getLoanId()),
                PaymentMapper.toMoney(request.getAmount()), request.getReceivedOn());
        return idempotent.run("payments", idempotencyKey, request, PaymentDto.class, () -> {
            PaymentDto created = PaymentMapper.toDto(receivePayment.execute(command));
            return ResponseEntity.accepted().location(URI.create("/v1/payments/" + created.getId())).body(created);
        });
    }

    @Override
    public ResponseEntity<PaymentDto> getPayment(UUID paymentId) {
        return ResponseEntity.ok(PaymentMapper.toDto(getPayment.execute(new PaymentId(paymentId))));
    }
}
