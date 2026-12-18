using LoanServicing.Payments.Application.Port.In;
using LoanServicing.Payments.Domain.Model;
using Microsoft.AspNetCore.Mvc;

namespace LoanServicing.Payments.Adapter.Web;

/// <summary>Implements the generated <see cref="Api.IPaymentsApiController"/>; the generated controller delegates here.</summary>
[NonController]
public sealed class PaymentsController(IReceivePayment receive, IGetPayment get, PaymentWebMapper mapper)
    : Api.IPaymentsApiController
{
    public Task<ActionResult<Api.Payment>> ReceivePaymentAsync(string idempotency_Key, Api.ReceivePaymentRequest body)
    {
        var view = receive.Receive(mapper.ToCommand(idempotency_Key, body));
        return Task.FromResult<ActionResult<Api.Payment>>(
            new AcceptedResult("/v1/payments/" + view.Payment.Id, mapper.ToDto(view)));
    }

    public Task<ActionResult<Api.Payment>> GetPaymentAsync(Guid paymentId) =>
        Task.FromResult<ActionResult<Api.Payment>>(
            new OkObjectResult(mapper.ToDto(get.Get(new IGetPayment.Query(new PaymentId(paymentId))))));
}
