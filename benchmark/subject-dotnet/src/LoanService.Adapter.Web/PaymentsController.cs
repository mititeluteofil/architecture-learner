using LoanServicing.LoanService.Adapter.Web.Generated;
using LoanServicing.LoanService.Application.Port.In;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace LoanServicing.LoanService.Adapter.Web;

[NonController]
public sealed class PaymentsController(IApplyPayment applyPayment, LoanDtoMapper mapper, IdempotentRequests idempotency)
    : IPaymentsApiController
{
    public Task<ActionResult<PaymentResponse>> ApplyPaymentAsync(Guid loanId, string idempotency_Key, PaymentRequest body)
    {
        var outcome = idempotency.Execute(idempotency_Key, body, StatusCodes.Status200OK,
            () => mapper.ToResponse(applyPayment.Handle(mapper.ToCommand(loanId, body))));
        return Task.FromResult<ActionResult<PaymentResponse>>(
            new ObjectResult(outcome.Body) { StatusCode = outcome.Status });
    }
}
