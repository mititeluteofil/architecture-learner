using LoanServicing.LoanApplication.Port.In;
using LoanServicing.LoanApplication.Port.Out;
using LoanServicing.LoanDomain.Error;
using LoanServicing.LoanDomain.Model;

namespace LoanServicing.LoanApplication.Service;

/// <summary>
/// Inbox, then apply, then reply (ADR-0024). It must run in one transaction with <c>applyPayment</c> being the plain
/// service: if the use case were its own transactional wrapper, the <see cref="DomainException"/> of a refused payment
/// would mark the shared transaction rollback-only and the rejection reply would be lost with it.
/// A <c>ConcurrentModification</c> is not caught: it rolls back the inbox row too, and the listener retries.
/// </summary>
public sealed class HandleApplyPaymentCommandService : IHandleApplyPaymentCommand
{
    private readonly IInbox _inbox;
    private readonly IApplyPayment _applyPayment;
    private readonly ILoanReplyPublisher _replies;

    public HandleApplyPaymentCommandService(IInbox inbox, IApplyPayment applyPayment, ILoanReplyPublisher replies)
    {
        _inbox = inbox;
        _applyPayment = applyPayment;
        _replies = replies;
    }

    public void Handle(IHandleApplyPaymentCommand.Command command)
    {
        if (!_inbox.FirstTime(command.CommandId))
        {
            return;
        }

        try
        {
            PaymentApplication result = _applyPayment.Execute(
                new IApplyPayment.Command(command.LoanId, command.PaymentId, command.Amount));
            _replies.Publish(new ILoanReplyPublisher.PaymentAppliedToLoan(command.SagaId, command.CommandId,
                command.PaymentId, command.LoanId, result.Applied, result.Excess));
        }
        catch (DomainException refused)
        {
            _replies.Publish(new ILoanReplyPublisher.PaymentRejectedByLoan(command.SagaId, command.CommandId,
                command.PaymentId, command.LoanId, Reason(refused)));
        }
    }

    /// <summary>
    /// ADR-0023 allows three reasons. A draft or paid-in-full loan takes no payments, which is closest to
    /// <c>LOAN_CLOSED</c>; an amount the loan's currency cannot hold is closest to <c>CURRENCY_MISMATCH</c>.
    /// </summary>
    private static ILoanReplyPublisher.Reason Reason(DomainException e) => e.Match(
        loanNotFound: _ => ILoanReplyPublisher.Reason.NotFound,
        illegalTransition: _ => ILoanReplyPublisher.Reason.LoanClosed,
        currencyMismatch: _ => ILoanReplyPublisher.Reason.CurrencyMismatch,
        invalidAmount: _ => ILoanReplyPublisher.Reason.CurrencyMismatch);
}
