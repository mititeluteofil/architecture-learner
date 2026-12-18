using LoanServicing.PaymentsApplication.Port.In;
using LoanServicing.PaymentsApplication.Port.Out;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace LoanServicing.PaymentsApplication.Service;

/// <summary>
/// Builds the use-case services with the saga engine they share. The engine and the services are internal, so the
/// bootstrap project wires services through this one class and the services stay free of framework code (ADR-0012).
/// </summary>
public sealed class PaymentsServices
{
    private readonly SagaEngine _engine;
    private readonly ISagaRepository _sagas;
    private readonly IPaymentRepository _payments;
    private readonly IRefundRepository _refunds;
    private readonly ILoanViews _loanViews;
    private readonly TimeProvider _clock;
    private readonly ILoggerFactory _logs;

    public PaymentsServices(ISagaRepository sagas, IPaymentRepository payments, IRefundRepository refunds,
        ILoanViews loanViews, IPaymentMessagePublisher publisher, ISagaAlerts alerts, TimeProvider clock,
        ILoggerFactory? loggerFactory = null)
    {
        _sagas = sagas;
        _payments = payments;
        _refunds = refunds;
        _loanViews = loanViews;
        _clock = clock;
        _logs = loggerFactory ?? NullLoggerFactory.Instance;
        _engine = new SagaEngine(sagas, payments, refunds, publisher, alerts, clock, _logs.CreateLogger<SagaEngine>());
    }

    public IReceivePayment ReceivePayment() =>
        new ReceivePaymentService(_payments, _sagas, _loanViews, _engine, _clock, _logs.CreateLogger<ReceivePaymentService>());

    public IGetPayment GetPayment() => new GetPaymentService(_payments, _sagas);

    public IHandleLoanReply HandleLoanReply(IInbox inbox) =>
        new HandleLoanReplyService(inbox, _sagas, _payments, _engine, _logs.CreateLogger<HandleLoanReplyService>());

    public IHandleLoanEvent HandleLoanEvent(IInbox inbox) =>
        new HandleLoanEventService(inbox, _loanViews, _logs.CreateLogger<HandleLoanEventService>());

    public ISweepSagas SweepSagas(IUnitOfWork unitOfWork) =>
        new SweepSagasService(_sagas, _payments, _engine, unitOfWork, _clock, _logs.CreateLogger<SweepSagasService>());

    public IProcessRefunds ProcessRefunds(IRefundGateway gateway, IUnitOfWork unitOfWork) =>
        new ProcessRefundsService(_sagas, _payments, _refunds, gateway, _engine, unitOfWork, _clock, _logs.CreateLogger<ProcessRefundsService>());
}
