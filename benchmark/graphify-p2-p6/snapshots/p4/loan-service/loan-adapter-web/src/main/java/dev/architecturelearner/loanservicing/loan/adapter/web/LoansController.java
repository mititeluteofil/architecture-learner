package dev.architecturelearner.loanservicing.loan.adapter.web;

import dev.architecturelearner.loanservicing.loan.adapter.web.api.LoansApi;
import dev.architecturelearner.loanservicing.loan.adapter.web.model.LoanDto;
import dev.architecturelearner.loanservicing.loan.adapter.web.model.LoanScheduleDto;
import dev.architecturelearner.loanservicing.loan.adapter.web.model.OriginateLoanRequestDto;
import dev.architecturelearner.loanservicing.loan.application.port.in.ActivateLoan;
import dev.architecturelearner.loanservicing.loan.application.port.in.CloseLoan;
import dev.architecturelearner.loanservicing.loan.application.port.in.GetLoan;
import dev.architecturelearner.loanservicing.loan.application.port.in.OriginateLoan;
import dev.architecturelearner.loanservicing.loan.domain.model.Loan;
import dev.architecturelearner.loanservicing.loan.domain.model.LoanId;
import org.springframework.http.ResponseEntity;
import org.springframework.web.bind.annotation.RestController;

import java.net.URI;
import java.util.UUID;

@RestController
public class LoansController implements LoansApi {

    private final OriginateLoan originateLoan;
    private final GetLoan getLoan;
    private final ActivateLoan activateLoan;
    private final CloseLoan closeLoan;
    private final IdempotentExecution idempotent;

    public LoansController(OriginateLoan originateLoan, GetLoan getLoan, ActivateLoan activateLoan,
                           CloseLoan closeLoan, IdempotentExecution idempotent) {
        this.originateLoan = originateLoan;
        this.getLoan = getLoan;
        this.activateLoan = activateLoan;
        this.closeLoan = closeLoan;
        this.idempotent = idempotent;
    }

    @Override
    public ResponseEntity<LoanDto> originateLoan(String idempotencyKey, OriginateLoanRequestDto request) {
        OriginateLoan.Command command = LoanMapper.toCommand(request);
        return idempotent.run("originate", idempotencyKey, request, LoanDto.class, () -> {
            Loan loan = originateLoan.execute(command);
            return ResponseEntity.created(URI.create("/v1/loans/" + loan.id())).body(LoanMapper.toDto(loan));
        });
    }

    @Override
    public ResponseEntity<LoanDto> getLoan(UUID loanId) {
        return ResponseEntity.ok(LoanMapper.toDto(getLoan.execute(new GetLoan.Command(LoanMapper.loanId(loanId)))));
    }

    @Override
    public ResponseEntity<LoanScheduleDto> getLoanSchedule(UUID loanId) {
        Loan loan = getLoan.execute(new GetLoan.Command(LoanMapper.loanId(loanId)));
        return ResponseEntity.ok(LoanMapper.toScheduleDto(loan));
    }

    @Override
    public ResponseEntity<LoanDto> activateLoan(UUID loanId, String idempotencyKey) {
        LoanId id = LoanMapper.loanId(loanId);
        return idempotent.run("activate:" + id, idempotencyKey, null, LoanDto.class,
                () -> ResponseEntity.ok(LoanMapper.toDto(activateLoan.execute(new ActivateLoan.Command(id)))));
    }

    @Override
    public ResponseEntity<LoanDto> closeLoan(UUID loanId, String idempotencyKey) {
        LoanId id = LoanMapper.loanId(loanId);
        return idempotent.run("close:" + id, idempotencyKey, null, LoanDto.class,
                () -> ResponseEntity.ok(LoanMapper.toDto(closeLoan.execute(new CloseLoan.Command(id)))));
    }
}
