using LoanServicing.LoanApplication.Port.In;
using LoanServicing.LoanDomain.Model;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Dto = LoanServicing.LoanAdapterWeb.Generated;

namespace LoanServicing.LoanAdapterWeb;

public sealed class PaymentsController : Dto.PaymentsControllerBase
{
    private readonly IApplyPayment _applyPayment;
    private readonly IdempotentExecution _idempotent;

    public PaymentsController(IApplyPayment applyPayment, IdempotentExecution idempotent)
    {
        _applyPayment = applyPayment;
        _idempotent = idempotent;
    }

    public override Task<ActionResult<Dto.PaymentResult>> ApplyPayment(Guid loanId, string idempotency_Key, Dto.PaymentRequest body)
    {
        LoanId id = LoanMapper.LoanId(loanId);
        Money amount = LoanMapper.ToMoney(body.Amount!);
        return Task.FromResult<ActionResult<Dto.PaymentResult>>(_idempotent.Run("payment:" + id, idempotency_Key, body, () =>
            new Reply(
                StatusCodes.Status200OK,
                LoanMapper.ToDto(_applyPayment.Execute(new IApplyPayment.Command(id, PaymentId.NewId(), amount))))));
    }
}
