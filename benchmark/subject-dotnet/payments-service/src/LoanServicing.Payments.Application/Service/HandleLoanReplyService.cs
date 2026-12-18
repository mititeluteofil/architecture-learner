using System.Diagnostics;
using LoanServicing.Payments.Application.Port.In;
using LoanServicing.Payments.Application.Port.Out;
using LoanServicing.Payments.Domain.Saga;

namespace LoanServicing.Payments.Application.Service;

public sealed class HandleLoanReplyService : IHandleLoanReply
{
    private readonly ISagaRepository _sagas;
    private readonly SagaCoordinator _coordinator;
    private readonly IUnitOfWork _unitOfWork;

    public HandleLoanReplyService(
        ISagaRepository sagas, IPaymentRepository payments, IRefundRepository refunds, ISagaMessages messages,
        ISagaAlerts alerts, IUnitOfWork unitOfWork, TimeProvider clock, SagaPolicy policy)
    {
        _sagas = sagas;
        _coordinator = new SagaCoordinator(sagas, payments, refunds, messages, alerts, clock, policy);
        _unitOfWork = unitOfWork;
    }

    public void Handle(IHandleLoanReply.Reply reply) =>
        _unitOfWork.InTransaction(() =>
        {
            var saga = _sagas.FindById(reply.SagaId);
            if (saga is not null)
            {
                _coordinator.Apply(saga, Input(reply));
            }
        });

    private static SagaInput Input(IHandleLoanReply.Reply reply) => reply switch
    {
        IHandleLoanReply.Applied applied => new SagaInput.LoanApplied(
            applied.CommandId, applied.AppliedAmount, applied.Excess),
        IHandleLoanReply.Rejected rejected => new SagaInput.LoanRejected(rejected.CommandId, rejected.Reason),
        _ => throw new UnreachableException(),
    };
}
