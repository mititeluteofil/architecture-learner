using LoanServicing.Loans.Adapter.Web.Idempotency;
using LoanServicing.Loans.Application.Port.In;
using LoanServicing.Loans.Domain.Model;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace LoanServicing.Loans.Adapter.Web;

/// <summary>Implements the generated <see cref="Api.IDelinquencyRunsApiController"/>.</summary>
[NonController]
public sealed class DelinquencyRunsController(IEvaluateDelinquency evaluate, IdempotentExecutor idempotency)
    : Api.IDelinquencyRunsApiController
{
    public Task<ActionResult<Api.DelinquencyRunResult>> StartDelinquencyRunAsync(
        string idempotency_Key, Api.DelinquencyRunRequest body)
    {
        // Ids are mapped before the idempotency check, so a non-v7 id is a 400 even on a replay.
        var ids = body.LoanIds.Select(id => new LoanId(id)).ToList();
        return Task.FromResult(idempotency.Execute(idempotency_Key, "startDelinquencyRun", body, () =>
        {
            foreach (var id in ids)
            {
                evaluate.Evaluate(new IEvaluateDelinquency.Command(id));
            }

            return (ActionResult<Api.DelinquencyRunResult>)new ObjectResult(
                new Api.DelinquencyRunResult { Evaluated = ids.Count }) { StatusCode = StatusCodes.Status202Accepted };
        }));
    }
}
