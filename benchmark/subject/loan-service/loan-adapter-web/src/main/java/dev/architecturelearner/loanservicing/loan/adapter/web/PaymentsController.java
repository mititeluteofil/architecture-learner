package dev.architecturelearner.loanservicing.loan.adapter.web;

import dev.architecturelearner.loanservicing.loan.adapter.web.api.PaymentsApi;
import org.springframework.http.ResponseEntity;
import org.springframework.web.bind.annotation.RestController;

import java.util.UUID;

/**
 * Payment intake moved to payments-service in P6 (ADR-0022). The route stays so old clients get a clear 410 with a
 * Problem Details body, whatever they send.
 */
@RestController
public class PaymentsController implements PaymentsApi {

    @Override
    public ResponseEntity<Void> applyPayment(UUID loanId, String idempotencyKey) {
        throw new PaymentsMoved();
    }
}
