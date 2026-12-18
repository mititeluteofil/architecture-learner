using LoanServicing.LoanApplication.Port.In;
using LoanServicing.LoanDomain.Model;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Dto = LoanServicing.LoanAdapterWeb.Generated;

namespace LoanServicing.LoanAdapterWeb;

public sealed class DelinquencyRunsController : Dto.DelinquencyRunsControllerBase
{
    private readonly IEvaluateDelinquency _evaluateDelinquency;
    private readonly IdempotentExecution _idempotent;

    public DelinquencyRunsController(IEvaluateDelinquency evaluateDelinquency, IdempotentExecution idempotent)
    {
        _evaluateDelinquency = evaluateDelinquency;
        _idempotent = idempotent;
    }

    public override Task<ActionResult<Dto.Loan>> RunDelinquencyEvaluation(string? idempotency_Key, Dto.DelinquencyRunRequest body)
    {
        LoanId id = LoanMapper.LoanId(body.LoanId!.Value);
        return Task.FromResult<ActionResult<Dto.Loan>>(_idempotent.Run("delinquency-run", idempotency_Key, body, () =>
            new Reply(
                StatusCodes.Status202Accepted,
                LoanMapper.ToDto(_evaluateDelinquency.Execute(new IEvaluateDelinquency.Command(id))))));
    }
}
