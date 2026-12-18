using LoanServicing.PaymentsService.Adapter.Web.Generated;
using LoanServicing.PaymentsService.Application.Port.In;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace LoanServicing.PaymentsService.Adapter.Web;

/// <summary>Implements the generated <see cref="IPaymentsApiController"/>; the generated controller does routing and binding.</summary>
[NonController]
public sealed class PaymentsController(
    IReceivePayment receivePayment,
    IGetPayment getPayment,
    PaymentDtoMapper mapper,
    IdempotentRequests idempotency,
    IHttpContextAccessor accessor) : IPaymentsApiController
{
    public Task<ActionResult<PaymentResponse>> ReceivePaymentAsync(string idempotency_Key, PaymentRequest body)
    {
        var outcome = idempotency.Execute(idempotency_Key, body, StatusCodes.Status202Accepted,
            () => mapper.ToResponse(receivePayment.Handle(mapper.ToCommand(body))));
        // Rebuilt from the body, so a replay carries the same Location without storing headers.
        var request = accessor.HttpContext!.Request;
        request.HttpContext.Response.Headers.Location =
            $"{request.Scheme}://{request.Host}{request.PathBase}/v1/payments/{outcome.Body!.PaymentId}";
        return Task.FromResult<ActionResult<PaymentResponse>>(
            new ObjectResult(outcome.Body) { StatusCode = outcome.Status });
    }

    public Task<ActionResult<PaymentResponse>> GetPaymentAsync(Guid paymentId) =>
        Task.FromResult<ActionResult<PaymentResponse>>(
            new ObjectResult(mapper.ToResponse(getPayment.Handle(new IGetPayment.Query(paymentId)))) { StatusCode = 200 });
}
