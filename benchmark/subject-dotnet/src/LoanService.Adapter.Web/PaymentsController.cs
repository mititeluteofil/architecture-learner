using LoanServicing.LoanService.Adapter.Web.Generated;
using Microsoft.AspNetCore.Mvc;

namespace LoanServicing.LoanService.Adapter.Web;

/// <summary><c>POST /v1/loans/{id}/payments</c> moved to payments-service (ADR-0022); it answers 410 and does nothing.</summary>
[NonController]
public sealed class PaymentsController : IPaymentsApiController
{
    public Task<IActionResult> ApplyPaymentAsync(Guid loanId) => throw new PaymentsMoved();
}
