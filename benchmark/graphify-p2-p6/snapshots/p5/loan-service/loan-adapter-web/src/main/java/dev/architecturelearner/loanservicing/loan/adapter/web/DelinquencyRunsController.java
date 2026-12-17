package dev.architecturelearner.loanservicing.loan.adapter.web;

import dev.architecturelearner.loanservicing.loan.adapter.web.api.DelinquencyRunsApi;
import dev.architecturelearner.loanservicing.loan.adapter.web.model.DelinquencyRunRequestDto;
import dev.architecturelearner.loanservicing.loan.adapter.web.model.LoanDto;
import dev.architecturelearner.loanservicing.loan.application.port.in.EvaluateDelinquency;
import dev.architecturelearner.loanservicing.loan.domain.model.LoanId;
import org.springframework.http.HttpStatus;
import org.springframework.http.ResponseEntity;
import org.springframework.web.bind.annotation.RestController;

@RestController
public class DelinquencyRunsController implements DelinquencyRunsApi {

    private final EvaluateDelinquency evaluateDelinquency;
    private final IdempotentExecution idempotent;

    public DelinquencyRunsController(EvaluateDelinquency evaluateDelinquency, IdempotentExecution idempotent) {
        this.evaluateDelinquency = evaluateDelinquency;
        this.idempotent = idempotent;
    }

    @Override
    public ResponseEntity<LoanDto> runDelinquencyEvaluation(DelinquencyRunRequestDto request,
                                                            String idempotencyKey) {
        LoanId id = LoanMapper.loanId(request.getLoanId());
        return idempotent.run("delinquency-run", idempotencyKey, request, LoanDto.class,
                () -> ResponseEntity.status(HttpStatus.ACCEPTED).body(
                        LoanMapper.toDto(evaluateDelinquency.execute(new EvaluateDelinquency.Command(id)))));
    }
}
