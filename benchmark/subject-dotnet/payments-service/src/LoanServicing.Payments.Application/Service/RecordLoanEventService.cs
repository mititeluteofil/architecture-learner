using LoanServicing.Payments.Application.Port.In;
using LoanServicing.Payments.Application.Port.Out;

namespace LoanServicing.Payments.Application.Service;

public sealed class RecordLoanEventService(ILoanViewRepository views) : IRecordLoanEvent
{
    public void Record(IRecordLoanEvent.Notice notice) =>
        views.Upsert(notice.LoanId, notice.Currency, notice.State, notice.At);
}
