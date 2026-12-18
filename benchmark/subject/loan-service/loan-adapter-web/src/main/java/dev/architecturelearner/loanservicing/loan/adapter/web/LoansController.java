package dev.architecturelearner.loanservicing.loan.adapter.web;

import dev.architecturelearner.loanservicing.loan.adapter.web.generated.api.LoansApi;
import dev.architecturelearner.loanservicing.loan.adapter.web.generated.model.LoanResponse;
import dev.architecturelearner.loanservicing.loan.adapter.web.generated.model.OriginateLoanRequest;
import dev.architecturelearner.loanservicing.loan.adapter.web.generated.model.ScheduleResponse;
import dev.architecturelearner.loanservicing.loan.application.port.in.ActivateLoan;
import dev.architecturelearner.loanservicing.loan.application.port.in.CloseLoan;
import dev.architecturelearner.loanservicing.loan.application.port.in.GetLoan;
import dev.architecturelearner.loanservicing.loan.application.port.in.OriginateLoan;
import dev.architecturelearner.loanservicing.loan.domain.model.LoanId;
import org.springframework.http.ResponseEntity;
import org.springframework.web.bind.annotation.RestController;
import org.springframework.web.servlet.support.ServletUriComponentsBuilder;

import java.net.URI;
import java.util.UUID;

@RestController
public class LoansController implements LoansApi {

    private final OriginateLoan originateLoan;
    private final GetLoan getLoan;
    private final ActivateLoan activateLoan;
    private final CloseLoan closeLoan;
    private final LoanDtoMapper mapper;
    private final IdempotentRequests idempotency;

    public LoansController(OriginateLoan originateLoan, GetLoan getLoan, ActivateLoan activateLoan,
                           CloseLoan closeLoan, LoanDtoMapper mapper, IdempotentRequests idempotency) {
        this.originateLoan = originateLoan;
        this.getLoan = getLoan;
        this.activateLoan = activateLoan;
        this.closeLoan = closeLoan;
        this.mapper = mapper;
        this.idempotency = idempotency;
    }

    @Override
    public ResponseEntity<LoanResponse> originateLoan(String idempotencyKey, OriginateLoanRequest request) {
        var outcome = idempotency.execute(idempotencyKey, request, LoanResponse.class, 201,
                () -> mapper.toResponse(originateLoan.handle(mapper.toCommand(request))));
        // Rebuilt from the body, so a replay carries the same Location without storing headers.
        return ResponseEntity.status(outcome.status()).location(locationOf(outcome.body())).body(outcome.body());
    }

    @Override
    public ResponseEntity<LoanResponse> getLoan(UUID loanId) {
        LoanId id = mapper.toLoanId(loanId);
        return ResponseEntity.ok(mapper.toResponse(getLoan.handle(new GetLoan.Command(id))));
    }

    @Override
    public ResponseEntity<ScheduleResponse> getLoanSchedule(UUID loanId) {
        LoanId id = mapper.toLoanId(loanId);
        return ResponseEntity.ok(mapper.toScheduleResponse(getLoan.handle(new GetLoan.Command(id))));
    }

    @Override
    public ResponseEntity<LoanResponse> activateLoan(UUID loanId, String idempotencyKey) {
        LoanId id = mapper.toLoanId(loanId);
        var outcome = idempotency.execute(idempotencyKey, null, LoanResponse.class, 200,
                () -> mapper.toResponse(activateLoan.handle(new ActivateLoan.Command(id))));
        return ResponseEntity.status(outcome.status()).body(outcome.body());
    }

    @Override
    public ResponseEntity<LoanResponse> closeLoan(UUID loanId, String idempotencyKey) {
        LoanId id = mapper.toLoanId(loanId);
        var outcome = idempotency.execute(idempotencyKey, null, LoanResponse.class, 200,
                () -> mapper.toResponse(closeLoan.handle(new CloseLoan.Command(id))));
        return ResponseEntity.status(outcome.status()).body(outcome.body());
    }

    private static URI locationOf(LoanResponse loan) {
        return ServletUriComponentsBuilder.fromCurrentContextPath().path("/v1/loans/{id}")
                .buildAndExpand(loan.getId()).toUri();
    }
}
