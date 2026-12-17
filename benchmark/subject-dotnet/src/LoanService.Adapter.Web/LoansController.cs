using LoanServicing.LoanService.Adapter.Web.Generated;
using LoanServicing.LoanService.Application.Port.In;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace LoanServicing.LoanService.Adapter.Web;

/// <summary>Implements the generated <see cref="ILoansApiController"/>; the generated controller does routing and binding.</summary>
[NonController]
public sealed class LoansController(
    IOriginateLoan originateLoan,
    IGetLoan getLoan,
    IActivateLoan activateLoan,
    ICloseLoan closeLoan,
    LoanDtoMapper mapper,
    IdempotentRequests idempotency,
    IHttpContextAccessor accessor) : ILoansApiController
{
    public Task<ActionResult<LoanResponse>> OriginateLoanAsync(string idempotency_Key, OriginateLoanRequest body)
    {
        var outcome = idempotency.Execute(idempotency_Key, body, StatusCodes.Status201Created,
            () => mapper.ToResponse(originateLoan.Handle(mapper.ToCommand(body))));
        // Rebuilt from the body, so a replay carries the same Location without storing headers.
        var request = accessor.HttpContext!.Request;
        request.HttpContext.Response.Headers.Location =
            $"{request.Scheme}://{request.Host}{request.PathBase}/v1/loans/{outcome.Body!.Id}";
        return Task.FromResult(Result(outcome));
    }

    public Task<ActionResult<LoanResponse>> GetLoanAsync(Guid loanId)
    {
        var id = mapper.ToLoanId(loanId);
        return Task.FromResult<ActionResult<LoanResponse>>(
            new ObjectResult(mapper.ToResponse(getLoan.Handle(new IGetLoan.Command(id)))) { StatusCode = 200 });
    }

    public Task<ActionResult<ScheduleResponse>> GetLoanScheduleAsync(Guid loanId)
    {
        var id = mapper.ToLoanId(loanId);
        return Task.FromResult<ActionResult<ScheduleResponse>>(
            new ObjectResult(mapper.ToScheduleResponse(getLoan.Handle(new IGetLoan.Command(id)))) { StatusCode = 200 });
    }

    public Task<ActionResult<LoanResponse>> ActivateLoanAsync(Guid loanId, string? idempotency_Key)
    {
        var id = mapper.ToLoanId(loanId);
        return Task.FromResult(Result(idempotency.Execute(idempotency_Key, null, StatusCodes.Status200OK,
            () => mapper.ToResponse(activateLoan.Handle(new IActivateLoan.Command(id))))));
    }

    public Task<ActionResult<LoanResponse>> CloseLoanAsync(Guid loanId, string? idempotency_Key)
    {
        var id = mapper.ToLoanId(loanId);
        return Task.FromResult(Result(idempotency.Execute(idempotency_Key, null, StatusCodes.Status200OK,
            () => mapper.ToResponse(closeLoan.Handle(new ICloseLoan.Command(id))))));
    }

    private static ActionResult<LoanResponse> Result(IdempotentRequests.Outcome<LoanResponse> outcome) =>
        new ObjectResult(outcome.Body) { StatusCode = outcome.Status };
}
