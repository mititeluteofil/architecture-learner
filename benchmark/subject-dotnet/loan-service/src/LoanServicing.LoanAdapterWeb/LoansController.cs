using LoanServicing.LoanApplication.Port.In;
using LoanServicing.LoanDomain.Model;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Dto = LoanServicing.LoanAdapterWeb.Generated;

namespace LoanServicing.LoanAdapterWeb;

public sealed class LoansController : Dto.LoansControllerBase
{
    private readonly IOriginateLoan _originateLoan;
    private readonly IGetLoan _getLoan;
    private readonly IActivateLoan _activateLoan;
    private readonly ICloseLoan _closeLoan;
    private readonly IdempotentExecution _idempotent;

    public LoansController(IOriginateLoan originateLoan, IGetLoan getLoan, IActivateLoan activateLoan, ICloseLoan closeLoan, IdempotentExecution idempotent)
    {
        _originateLoan = originateLoan;
        _getLoan = getLoan;
        _activateLoan = activateLoan;
        _closeLoan = closeLoan;
        _idempotent = idempotent;
    }

    public override Task<ActionResult<Dto.Loan>> OriginateLoan(string idempotency_Key, Dto.OriginateLoanRequest body)
    {
        // The command is mapped first: a request the domain refuses is not stored under the key.
        IOriginateLoan.Command command = LoanMapper.ToCommand(body);
        return Task.FromResult<ActionResult<Dto.Loan>>(_idempotent.Run("originate", idempotency_Key, body, () =>
        {
            Loan loan = _originateLoan.Execute(command);
            return new Reply(StatusCodes.Status201Created, LoanMapper.ToDto(loan), "/v1/loans/" + loan.Id);
        }));
    }

    public override Task<ActionResult<Dto.Loan>> GetLoan(Guid loanId)
    {
        Loan loan = _getLoan.Execute(new IGetLoan.Command(LoanMapper.LoanId(loanId)));
        return Task.FromResult<ActionResult<Dto.Loan>>(new JsonBodyResult(StatusCodes.Status200OK, null, WebJson.Serialize(LoanMapper.ToDto(loan))));
    }

    public override Task<ActionResult<Dto.LoanSchedule>> GetLoanSchedule(Guid loanId)
    {
        Loan loan = _getLoan.Execute(new IGetLoan.Command(LoanMapper.LoanId(loanId)));
        return Task.FromResult<ActionResult<Dto.LoanSchedule>>(new JsonBodyResult(StatusCodes.Status200OK, null, WebJson.Serialize(LoanMapper.ToScheduleDto(loan))));
    }

    public override Task<ActionResult<Dto.Loan>> ActivateLoan(Guid loanId, string? idempotency_Key)
    {
        LoanId id = LoanMapper.LoanId(loanId);
        return Task.FromResult<ActionResult<Dto.Loan>>(_idempotent.Run("activate:" + id, idempotency_Key, null, () =>
            new Reply(StatusCodes.Status200OK, LoanMapper.ToDto(_activateLoan.Execute(new IActivateLoan.Command(id))))));
    }

    public override Task<ActionResult<Dto.Loan>> CloseLoan(Guid loanId, string? idempotency_Key)
    {
        LoanId id = LoanMapper.LoanId(loanId);
        return Task.FromResult<ActionResult<Dto.Loan>>(_idempotent.Run("close:" + id, idempotency_Key, null, () =>
            new Reply(StatusCodes.Status200OK, LoanMapper.ToDto(_closeLoan.Execute(new ICloseLoan.Command(id))))));
    }
}
