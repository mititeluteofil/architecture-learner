using Microsoft.AspNetCore.Mvc;
using Dto = LoanServicing.LoanAdapterWeb.Generated;

namespace LoanServicing.LoanAdapterWeb;

/// <summary>
/// Payment intake moved to payments-service in P6 (ADR-0022). The route stays so old clients get a clear 410 with a
/// Problem Details body, whatever they send.
/// </summary>
public sealed class PaymentsController : Dto.PaymentsControllerBase
{
    // NSwag marks the deprecated operation [Obsolete]; the override has to carry it, as warnings are errors.
    [Obsolete("Removed in P6; payments are taken by payments-service")]
    public override Task<IActionResult> ApplyPayment(Guid loanId, string? idempotency_Key) => throw new PaymentsMoved();
}
