using LoanServicing.Loans.Adapter.Web.Idempotency;
using LoanServicing.Loans.Application.Port.In;
using LoanServicing.Loans.Domain.Model;
using Microsoft.AspNetCore.Mvc;

namespace LoanServicing.Loans.Adapter.Web;

/// <summary>Implements the generated <see cref="Api.ILoansApiController"/>; the generated controller delegates here.</summary>
[NonController]
public sealed class LoansController(
    IOriginateLoan originate,
    IGetLoan getLoan,
    IActivateLoan activate,
    IApplyPayment applyPayment,
    ICloseLoan close,
    LoanWebMapper mapper,
    IdempotentExecutor idempotency) : Api.ILoansApiController
{
    public Task<ActionResult<Api.Loan>> OriginateLoanAsync(string idempotency_Key, Api.OriginateLoanRequest body) =>
        Task.FromResult(idempotency.Execute(idempotency_Key, "originateLoan", body, () =>
        {
            var id = originate.Originate(mapper.ToCommand(body));
            var dto = mapper.ToDto(getLoan.Get(new IGetLoan.Query(id)));
            return (ActionResult<Api.Loan>)new CreatedResult("/v1/loans/" + id, dto);
        }));

    public Task<ActionResult<Api.Loan>> GetLoanAsync(Guid loanId) =>
        Task.FromResult<ActionResult<Api.Loan>>(
            new OkObjectResult(mapper.ToDto(getLoan.Get(new IGetLoan.Query(new LoanId(loanId))))));

    public Task<ActionResult<Api.LoanSchedule>> GetLoanScheduleAsync(Guid loanId) =>
        Task.FromResult<ActionResult<Api.LoanSchedule>>(
            new OkObjectResult(mapper.ToScheduleDto(getLoan.Get(new IGetLoan.Query(new LoanId(loanId))))));

    public Task<ActionResult<Api.Loan>> ActivateLoanAsync(Guid loanId, string idempotency_Key)
    {
        var id = new LoanId(loanId);
        return Task.FromResult(idempotency.Execute(idempotency_Key, "activateLoan:" + id, null, () =>
        {
            activate.Activate(new IActivateLoan.Command(id));
            return (ActionResult<Api.Loan>)new OkObjectResult(mapper.ToDto(getLoan.Get(new IGetLoan.Query(id))));
        }));
    }

    public Task<ActionResult<Api.PaymentResult>> ApplyPaymentAsync(
        Guid loanId, string idempotency_Key, Api.ApplyPaymentRequest body)
    {
        var id = new LoanId(loanId);
        return Task.FromResult(idempotency.Execute(idempotency_Key, "applyPayment:" + id, body, () =>
        {
            var command = mapper.ToCommand(id, mapper.NewPaymentId(), body);
            return (ActionResult<Api.PaymentResult>)new OkObjectResult(mapper.ToDto(applyPayment.Apply(command)));
        }));
    }

    public Task<ActionResult<Api.Loan>> CloseLoanAsync(Guid loanId, string idempotency_Key)
    {
        var id = new LoanId(loanId);
        return Task.FromResult(idempotency.Execute(idempotency_Key, "closeLoan:" + id, null, () =>
        {
            close.Close(new ICloseLoan.Command(id));
            return (ActionResult<Api.Loan>)new OkObjectResult(mapper.ToDto(getLoan.Get(new IGetLoan.Query(id))));
        }));
    }
}
