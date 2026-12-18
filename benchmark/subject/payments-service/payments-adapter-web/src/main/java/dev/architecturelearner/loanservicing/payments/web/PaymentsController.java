package dev.architecturelearner.loanservicing.payments.web;

import dev.architecturelearner.loanservicing.payments.application.port.in.GetPayment;
import dev.architecturelearner.loanservicing.payments.application.port.in.ReceivePayment;
import dev.architecturelearner.loanservicing.payments.domain.model.PaymentId;
import dev.architecturelearner.loanservicing.payments.web.api.PaymentsApi;
import dev.architecturelearner.loanservicing.payments.web.model.PaymentDto;
import dev.architecturelearner.loanservicing.payments.web.model.ReceivePaymentRequestDto;
import org.springframework.http.ResponseEntity;
import org.springframework.web.bind.annotation.RestController;

import java.net.URI;
import java.util.UUID;

@RestController
public class PaymentsController implements PaymentsApi {

    private final ReceivePayment receive;
    private final GetPayment get;
    private final PaymentWebMapper mapper;

    public PaymentsController(ReceivePayment receive, GetPayment get, PaymentWebMapper mapper) {
        this.receive = receive;
        this.get = get;
        this.mapper = mapper;
    }

    @Override
    public ResponseEntity<PaymentDto> receivePayment(String idempotencyKey, ReceivePaymentRequestDto request) {
        var view = receive.receive(mapper.toCommand(idempotencyKey, request));
        return ResponseEntity.accepted().location(URI.create("/v1/payments/" + view.payment().id()))
            .body(mapper.toDto(view));
    }

    @Override
    public ResponseEntity<PaymentDto> getPayment(UUID paymentId) {
        return ResponseEntity.ok(mapper.toDto(get.get(new GetPayment.Query(new PaymentId(paymentId)))));
    }
}
