package dev.architecturelearner.loanservicing.loan.web;

import dev.architecturelearner.loanservicing.loan.application.port.in.ActivateLoan;
import dev.architecturelearner.loanservicing.loan.application.port.in.ApplyPayment;
import dev.architecturelearner.loanservicing.loan.application.port.in.CloseLoan;
import dev.architecturelearner.loanservicing.loan.application.port.in.GetLoan;
import dev.architecturelearner.loanservicing.loan.application.port.in.OriginateLoan;
import dev.architecturelearner.loanservicing.loan.domain.model.LoanId;
import dev.architecturelearner.loanservicing.loan.web.api.LoansApi;
import dev.architecturelearner.loanservicing.loan.web.idempotency.IdempotentExecutor;
import dev.architecturelearner.loanservicing.loan.web.model.ApplyPaymentRequestDto;
import dev.architecturelearner.loanservicing.loan.web.model.LoanDto;
import dev.architecturelearner.loanservicing.loan.web.model.LoanScheduleDto;
import dev.architecturelearner.loanservicing.loan.web.model.OriginateLoanRequestDto;
import dev.architecturelearner.loanservicing.loan.web.model.PaymentResultDto;
import org.springframework.http.ResponseEntity;
import org.springframework.web.bind.annotation.RestController;

import java.net.URI;
import java.util.UUID;

@RestController
public class LoansController implements LoansApi {

    private final OriginateLoan originate;
    private final GetLoan getLoan;
    private final ActivateLoan activate;
    private final ApplyPayment applyPayment;
    private final CloseLoan close;
    private final LoanWebMapper mapper;
    private final IdempotentExecutor idempotency;

    public LoansController(OriginateLoan originate, GetLoan getLoan, ActivateLoan activate,
                           ApplyPayment applyPayment, CloseLoan close, LoanWebMapper mapper,
                           IdempotentExecutor idempotency) {
        this.originate = originate;
        this.getLoan = getLoan;
        this.activate = activate;
        this.applyPayment = applyPayment;
        this.close = close;
        this.mapper = mapper;
        this.idempotency = idempotency;
    }

    @Override
    public ResponseEntity<LoanDto> originateLoan(String idempotencyKey, OriginateLoanRequestDto request) {
        return idempotency.execute(idempotencyKey, "originateLoan", request, () -> {
            LoanId id = originate.originate(mapper.toCommand(request));
            LoanDto body = mapper.toDto(getLoan.get(new GetLoan.Query(id)));
            return ResponseEntity.created(URI.create("/v1/loans/" + id)).body(body);
        });
    }

    @Override
    public ResponseEntity<LoanDto> getLoan(UUID loanId) {
        return ResponseEntity.ok(mapper.toDto(getLoan.get(new GetLoan.Query(new LoanId(loanId)))));
    }

    @Override
    public ResponseEntity<LoanScheduleDto> getLoanSchedule(UUID loanId) {
        return ResponseEntity.ok(mapper.toScheduleDto(getLoan.get(new GetLoan.Query(new LoanId(loanId)))));
    }

    @Override
    public ResponseEntity<LoanDto> activateLoan(UUID loanId, String idempotencyKey) {
        LoanId id = new LoanId(loanId);
        return idempotency.execute(idempotencyKey, "activateLoan:" + id, null, () -> {
            activate.activate(new ActivateLoan.Command(id));
            return ResponseEntity.ok(mapper.toDto(getLoan.get(new GetLoan.Query(id))));
        });
    }

    @Override
    public ResponseEntity<PaymentResultDto> applyPayment(UUID loanId, String idempotencyKey,
                                                         ApplyPaymentRequestDto request) {
        LoanId id = new LoanId(loanId);
        return idempotency.execute(idempotencyKey, "applyPayment:" + id, request, () -> {
            var command = mapper.toCommand(id, mapper.newPaymentId(), request);
            return ResponseEntity.ok(mapper.toDto(applyPayment.apply(command)));
        });
    }

    @Override
    public ResponseEntity<LoanDto> closeLoan(UUID loanId, String idempotencyKey) {
        LoanId id = new LoanId(loanId);
        return idempotency.execute(idempotencyKey, "closeLoan:" + id, null, () -> {
            close.close(new CloseLoan.Command(id));
            return ResponseEntity.ok(mapper.toDto(getLoan.get(new GetLoan.Query(id))));
        });
    }
}
