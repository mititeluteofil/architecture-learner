using LoanServicing.PaymentsApplication.Port.In;
using LoanServicing.PaymentsApplication.Port.Out;
using LoanServicing.PaymentsDomain.Model;
using LoanServicing.PaymentsDomain.Saga;
using Microsoft.Extensions.Logging;

namespace LoanServicing.PaymentsApplication.Service;

internal sealed class ReceivePaymentService : IReceivePayment
{
    private readonly IPaymentRepository _payments;
    private readonly ISagaRepository _sagas;
    private readonly ILoanViews _loanViews;
    private readonly SagaEngine _engine;
    private readonly TimeProvider _clock;
    private readonly ILogger _log;

    internal ReceivePaymentService(IPaymentRepository payments, ISagaRepository sagas, ILoanViews loanViews,
        SagaEngine engine, TimeProvider clock, ILogger log)
    {
        _payments = payments;
        _sagas = sagas;
        _loanViews = loanViews;
        _engine = engine;
        _clock = clock;
        _log = log;
    }

    public IGetPayment.View Execute(IReceivePayment.Command command)
    {
        DateOnly receivedOn = command.ReceivedOn ?? DateOnly.FromDateTime(_clock.GetUtcNow().UtcDateTime);
        Payment payment = Payment.Receive(PaymentId.NewId(), command.LoanId, command.Amount, receivedOn);
        // loan_view is a cache: it can warn, but only the loan decides (ADR-0022).
        ILoanViews.LoanView? view = _loanViews.Find(payment.LoanId);
        if (view is not null && !view.Currency.Equals(payment.Amount.Currency))
        {
            _log.LogWarning("Payment {PaymentId} is in {PaymentCurrency} but loan {LoanId} is in {LoanCurrency}; the loan will decide",
                payment.Id, payment.Amount.Currency, payment.LoanId, view.Currency);
        }

        _payments.Save(payment);
        Saga saga = Saga.Start(SagaId.NewId(), payment.Id);
        _sagas.Insert(saga);
        Saga started = _engine.Run(saga, payment, new SagaInput.Start());
        return GetPaymentService.View(payment, started.State);
    }
}
