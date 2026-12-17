package dev.architecturelearner.loanservicing.loan.adapter.web;

import dev.architecturelearner.loanservicing.loan.adapter.web.api.PaymentsApi;
import dev.architecturelearner.loanservicing.loan.adapter.web.model.PaymentRequestDto;
import dev.architecturelearner.loanservicing.loan.adapter.web.model.PaymentResultDto;
import dev.architecturelearner.loanservicing.loan.application.port.in.ApplyPayment;
import dev.architecturelearner.loanservicing.loan.domain.model.LoanId;
import dev.architecturelearner.loanservicing.loan.domain.model.PaymentId;
import org.springframework.http.ResponseEntity;
import org.springframework.web.bind.annotation.RestController;

import java.util.UUID;

@RestController
public class PaymentsController implements PaymentsApi {

    private final ApplyPayment applyPayment;
    private final IdempotentExecution idempotent;

    public PaymentsController(ApplyPayment applyPayment, IdempotentExecution idempotent) {
        this.applyPayment = applyPayment;
        this.idempotent = idempotent;
    }

    @Override
    public ResponseEntity<PaymentResultDto> applyPayment(UUID loanId, String idempotencyKey,
                                                         PaymentRequestDto request) {
        LoanId id = LoanMapper.loanId(loanId);
        var amount = LoanMapper.toMoney(request.getAmount());
        return idempotent.run("payment:" + id, idempotencyKey, request, PaymentResultDto.class,
                () -> ResponseEntity.ok(LoanMapper.toDto(
                        applyPayment.execute(new ApplyPayment.Command(id, PaymentId.newId(), amount)))));
    }
}
