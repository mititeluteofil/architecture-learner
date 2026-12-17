package dev.architecturelearner.loanservicing.payments.adapter.web;

import dev.architecturelearner.loanservicing.payments.adapter.web.generated.api.PaymentsApi;
import dev.architecturelearner.loanservicing.payments.adapter.web.generated.model.PaymentRequest;
import dev.architecturelearner.loanservicing.payments.adapter.web.generated.model.PaymentResponse;
import dev.architecturelearner.loanservicing.payments.application.port.in.GetPayment;
import dev.architecturelearner.loanservicing.payments.application.port.in.ReceivePayment;
import org.springframework.http.ResponseEntity;
import org.springframework.web.bind.annotation.RestController;
import org.springframework.web.servlet.support.ServletUriComponentsBuilder;

import java.net.URI;
import java.util.UUID;

@RestController
public class PaymentsController implements PaymentsApi {

    private final ReceivePayment receivePayment;
    private final GetPayment getPayment;
    private final PaymentDtoMapper mapper;
    private final IdempotentRequests idempotency;

    public PaymentsController(ReceivePayment receivePayment, GetPayment getPayment, PaymentDtoMapper mapper,
                              IdempotentRequests idempotency) {
        this.receivePayment = receivePayment;
        this.getPayment = getPayment;
        this.mapper = mapper;
        this.idempotency = idempotency;
    }

    @Override
    public ResponseEntity<PaymentResponse> receivePayment(String idempotencyKey, PaymentRequest request) {
        var outcome = idempotency.execute(idempotencyKey, request, PaymentResponse.class, 202,
                () -> mapper.toResponse(receivePayment.handle(mapper.toCommand(request))));
        // Rebuilt from the body, so a replay carries the same Location without storing headers.
        return ResponseEntity.status(outcome.status()).location(locationOf(outcome.body())).body(outcome.body());
    }

    @Override
    public ResponseEntity<PaymentResponse> getPayment(UUID paymentId) {
        return ResponseEntity.ok(mapper.toResponse(getPayment.handle(new GetPayment.Query(paymentId))));
    }

    private static URI locationOf(PaymentResponse payment) {
        return ServletUriComponentsBuilder.fromCurrentContextPath().path("/v1/payments/{id}")
                .buildAndExpand(payment.getPaymentId()).toUri();
    }
}
