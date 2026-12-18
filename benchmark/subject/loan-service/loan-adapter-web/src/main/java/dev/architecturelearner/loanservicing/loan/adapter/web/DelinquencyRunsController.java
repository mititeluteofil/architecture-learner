package dev.architecturelearner.loanservicing.loan.adapter.web;

import dev.architecturelearner.loanservicing.loan.adapter.web.generated.api.DelinquencyRunsApi;
import dev.architecturelearner.loanservicing.loan.adapter.web.generated.model.DelinquencyRunRequest;
import dev.architecturelearner.loanservicing.loan.application.port.in.EvaluateDelinquency;
import org.springframework.http.ResponseEntity;
import org.springframework.web.bind.annotation.RestController;

/** A run evaluates one loan: the use case takes a single loan id and the repository cannot list loans. */
@RestController
public class DelinquencyRunsController implements DelinquencyRunsApi {

    private final EvaluateDelinquency evaluateDelinquency;
    private final LoanDtoMapper mapper;
    private final IdempotentRequests idempotency;

    public DelinquencyRunsController(EvaluateDelinquency evaluateDelinquency, LoanDtoMapper mapper,
                                     IdempotentRequests idempotency) {
        this.evaluateDelinquency = evaluateDelinquency;
        this.mapper = mapper;
        this.idempotency = idempotency;
    }

    @Override
    public ResponseEntity<Void> runDelinquencyEvaluation(DelinquencyRunRequest request, String idempotencyKey) {
        var command = mapper.toCommand(request);
        var outcome = idempotency.execute(idempotencyKey, request, Void.class, 202, () -> {
            evaluateDelinquency.handle(command);
            return null;
        });
        return ResponseEntity.status(outcome.status()).build();
    }
}
