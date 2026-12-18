using LoanServicing.PaymentsService.Adapter.Persistence;
using LoanServicing.PaymentsService.Application.Port.In;

namespace LoanServicing.PaymentsService.Bootstrap;

/// <summary>
/// Runs each use case in one transaction (ADR-0011): a saga change, its outbox rows, its refund request and its inbox
/// row commit or roll back together (ADR-0020, ADR-0024). Reads run read-only at REPEATABLE READ, because a payment
/// and its saga are two queries and must come from one snapshot. Counterpart of Java's <c>TransactionTemplate</c>.
/// </summary>
internal sealed class TransactionalUseCases(
    PaymentsDatabase db,
    IReceivePayment receive,
    IGetPayment get,
    IHandleLoanReply handleReply,
    ITrackLoan track,
    ISweepTimedOutSagas sweep,
    IIssueRequestedRefunds issue)
    : IReceivePayment, IGetPayment, IHandleLoanReply, ITrackLoan, ISweepTimedOutSagas, IIssueRequestedRefunds
{
    IGetPayment.PaymentView IReceivePayment.Handle(IReceivePayment.Command command) =>
        db.InTransaction(() => receive.Handle(command));

    IGetPayment.PaymentView IGetPayment.Handle(IGetPayment.Query query) =>
        db.InReadOnlyTransaction(() => get.Handle(query));

    void IHandleLoanReply.Handle(Guid messageId, IHandleLoanReply.Reply reply) =>
        db.InTransaction(() => handleReply.Handle(messageId, reply));

    void ITrackLoan.Handle(Guid messageId, ITrackLoan.LoanChange change) =>
        db.InTransaction(() => track.Handle(messageId, change));

    int ISweepTimedOutSagas.Sweep() => db.InTransaction(sweep.Sweep);

    int IIssueRequestedRefunds.Issue() => db.InTransaction(issue.Issue);
}
