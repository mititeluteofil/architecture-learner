using LoanServicing.LoanService.Domain.Event;
using LoanServicing.LoanService.Domain.Model;

namespace LoanServicing.LoanService.Adapter.Persistence.Tests;

/// <summary>One sample of every domain event.</summary>
internal static class Samples
{
    internal static List<LoanEvent> OneOfEach()
    {
        var id = LoanId.NewId();
        var on = new DateOnly(2025, 3, 1);
        return
        [
            new LoanOriginated(id, new BorrowerId(Guid.NewGuid()), Loans.EurAmount("1200.00"), new InterestRate(6.5m), new Term(12)),
            new LoanActivated(id, on),
            new PaymentApplied(id, Loans.PaymentId(), Loans.EurAmount("100.00"), Loans.EurAmount("0.00"), on),
            new LoanDelinquent(id, 45, on),
            new LoanCured(id, on),
            new LoanPaidInFull(id, on),
            new LoanClosed(id, on),
        ];
    }

    internal static object Of(Type type) => OneOfEach().Single(e => e.GetType() == type);
}
