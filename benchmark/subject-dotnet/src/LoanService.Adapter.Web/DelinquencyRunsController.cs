using LoanServicing.LoanService.Adapter.Web.Generated;
using LoanServicing.LoanService.Application.Port.In;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace LoanServicing.LoanService.Adapter.Web;

/// <summary>A run evaluates one loan: the use case takes a single loan id and the repository cannot list loans.</summary>
[NonController]
public sealed class DelinquencyRunsController(
    IEvaluateDelinquency evaluateDelinquency, LoanDtoMapper mapper, IdempotentRequests idempotency)
    : IDelinquencyRunsApiController
{
    public Task<IActionResult> RunDelinquencyEvaluationAsync(string? idempotency_Key, DelinquencyRunRequest body)
    {
        var command = mapper.ToCommand(body);
        var status = idempotency.Execute(idempotency_Key, body, StatusCodes.Status202Accepted,
            () => { evaluateDelinquency.Handle(command); });
        return Task.FromResult<IActionResult>(new StatusCodeResult(status));
    }
}
