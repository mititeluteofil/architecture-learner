package dev.architecturelearner.loanservicing.loan.adapter.web;

import dev.architecturelearner.loanservicing.loan.adapter.web.generated.api.PaymentsApi;
import dev.architecturelearner.loanservicing.loan.adapter.web.generated.model.PaymentRequest;
import dev.architecturelearner.loanservicing.loan.adapter.web.generated.model.PaymentResponse;
import dev.architecturelearner.loanservicing.loan.application.port.in.ApplyPayment;
import org.springframework.http.ResponseEntity;
import org.springframework.web.bind.annotation.RestController;

import java.util.UUID;

@RestController
public class PaymentsController implements PaymentsApi {

    private final ApplyPayment applyPayment;
    private final LoanDtoMapper mapper;
    private final IdempotentRequests idempotency;

    public PaymentsController(ApplyPayment applyPayment, LoanDtoMapper mapper, IdempotentRequests idempotency) {
        this.applyPayment = applyPayment;
        this.mapper = mapper;
        this.idempotency = idempotency;
    }

    @Override
    public ResponseEntity<PaymentResponse> applyPayment(UUID loanId, String idempotencyKey, PaymentRequest request) {
        var outcome = idempotency.execute(idempotencyKey, request, PaymentResponse.class, 200,
                () -> mapper.toResponse(applyPayment.handle(mapper.toCommand(loanId, request))));
        return ResponseEntity.status(outcome.status()).body(outcome.body());
    }
}
