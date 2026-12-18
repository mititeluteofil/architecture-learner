using LoanServicing.PaymentsService.Application.Port.Out;
using LoanServicing.PaymentsService.Domain.Model;

namespace LoanServicing.PaymentsService.Application.Testing;

public sealed class InMemoryLoanViews : ILoanViews
{
    private readonly Dictionary<Guid, ILoanViews.LoanView> _views = [];

    public void Upsert(Guid loanId, string state, Currency? currency)
    {
        var kept = currency ?? (_views.TryGetValue(loanId, out var old) ? old.Currency : null);
        _views[loanId] = new ILoanViews.LoanView(loanId, kept, state);
    }

    public ILoanViews.LoanView? Find(Guid loanId) => _views.GetValueOrDefault(loanId);
}
