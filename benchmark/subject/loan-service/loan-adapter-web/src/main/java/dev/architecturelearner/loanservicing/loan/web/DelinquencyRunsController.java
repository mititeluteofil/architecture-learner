package dev.architecturelearner.loanservicing.loan.web;

import dev.architecturelearner.loanservicing.loan.application.port.in.EvaluateDelinquency;
import dev.architecturelearner.loanservicing.loan.domain.model.LoanId;
import dev.architecturelearner.loanservicing.loan.web.api.DelinquencyRunsApi;
import dev.architecturelearner.loanservicing.loan.web.idempotency.IdempotentExecutor;
import dev.architecturelearner.loanservicing.loan.web.model.DelinquencyRunRequestDto;
import dev.architecturelearner.loanservicing.loan.web.model.DelinquencyRunResultDto;
import org.springframework.http.ResponseEntity;
import org.springframework.web.bind.annotation.RestController;

import java.util.List;

@RestController
public class DelinquencyRunsController implements DelinquencyRunsApi {

    private final EvaluateDelinquency evaluate;
    private final IdempotentExecutor idempotency;

    public DelinquencyRunsController(EvaluateDelinquency evaluate, IdempotentExecutor idempotency) {
        this.evaluate = evaluate;
        this.idempotency = idempotency;
    }

    @Override
    public ResponseEntity<DelinquencyRunResultDto> startDelinquencyRun(DelinquencyRunRequestDto request,
                                                                       String idempotencyKey) {
        List<LoanId> ids = request.getLoanIds().stream().map(LoanId::new).toList();
        return idempotency.execute(idempotencyKey, "startDelinquencyRun", request, () -> {
            ids.forEach(id -> evaluate.evaluate(new EvaluateDelinquency.Command(id)));
            return ResponseEntity.accepted().body(new DelinquencyRunResultDto(ids.size()));
        });
    }
}
