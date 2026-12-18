using LoanServicing.PaymentsApplication.Port.In;
using LoanServicing.PaymentsDomain.Model;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Dto = LoanServicing.PaymentsAdapterWeb.Generated;

namespace LoanServicing.PaymentsAdapterWeb;

public sealed class PaymentsController : Dto.PaymentsControllerBase
{
    private readonly IReceivePayment _receivePayment;
    private readonly IGetPayment _getPayment;
    private readonly IdempotentExecution _idempotent;

    public PaymentsController(IReceivePayment receivePayment, IGetPayment getPayment, IdempotentExecution idempotent)
    {
        _receivePayment = receivePayment;
        _getPayment = getPayment;
        _idempotent = idempotent;
    }

    /// <summary>202: the payment is stored and its saga started; the loan is told asynchronously (ADR-0023).</summary>
    public override Task<ActionResult<Dto.Payment>> ReceivePayment(string idempotency_Key, Dto.ReceivePaymentRequest body)
    {
        // The command is mapped first: a request the domain refuses is not stored under the key.
        var command = new IReceivePayment.Command(new LoanId(body.LoanId!.Value), PaymentMapper.ToMoney(body.Amount!), body.ReceivedOn);
        return Task.FromResult<ActionResult<Dto.Payment>>(_idempotent.Run("payments", idempotency_Key, body, () =>
        {
            Dto.Payment created = PaymentMapper.ToDto(_receivePayment.Execute(command));
            return new Reply(StatusCodes.Status202Accepted, created, "/v1/payments/" + created.Id);
        }));
    }

    public override Task<ActionResult<Dto.Payment>> GetPayment(Guid paymentId)
    {
        IGetPayment.View view = _getPayment.Execute(new PaymentId(paymentId));
        return Task.FromResult<ActionResult<Dto.Payment>>(
            new JsonBodyResult(StatusCodes.Status200OK, null, WebJson.Serialize(PaymentMapper.ToDto(view))));
    }
}
