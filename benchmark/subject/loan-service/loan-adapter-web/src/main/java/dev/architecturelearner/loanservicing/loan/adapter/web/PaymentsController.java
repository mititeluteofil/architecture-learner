package dev.architecturelearner.loanservicing.loan.adapter.web;

import dev.architecturelearner.loanservicing.loan.adapter.web.generated.api.PaymentsApi;
import org.springframework.http.ResponseEntity;
import org.springframework.web.bind.annotation.RestController;

import java.util.UUID;

/** {@code POST /v1/loans/{id}/payments} moved to payments-service (ADR-0022); it answers 410 and does nothing. */
@RestController
public class PaymentsController implements PaymentsApi {

    @Override
    public ResponseEntity<Void> applyPayment(UUID loanId) {
        throw new PaymentsMoved();
    }
}
