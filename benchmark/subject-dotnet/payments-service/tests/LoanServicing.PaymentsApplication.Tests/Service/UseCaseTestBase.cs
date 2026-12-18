using System.Globalization;
using LoanServicing.PaymentsApplication.Port.In;
using LoanServicing.PaymentsApplication.Service;
using LoanServicing.PaymentsApplication.Tests.Testing;
using LoanServicing.PaymentsDomain.Model;
using LoanServicing.PaymentsDomain.Saga;

namespace LoanServicing.PaymentsApplication.Tests.Service;

/// <summary>Wires every service by hand against the in-memory adapters.</summary>
public abstract class UseCaseTestBase
{
    protected static readonly Currency Eur = Currency.GetInstance("EUR");
    protected static readonly LoanId Loan = new(Guid.NewGuid());

    protected readonly Fakes.MutableClock Clock = new();
    protected readonly Fakes.InMemoryPayments Payments = new();
    protected readonly Fakes.InMemorySagas Sagas = new();
    protected readonly Fakes.InMemoryRefunds Refunds = new();
    protected readonly Fakes.RecordingPublisher Publisher = new();
    protected readonly Fakes.InMemoryInbox Inbox = new();
    protected readonly Fakes.InMemoryLoanViews LoanViews = new();
    protected readonly Fakes.RecordingAlerts Alerts = new();
    protected readonly Fakes.ScriptedRefundGateway Gateway = new();

    protected readonly PaymentsServices Services;
    protected readonly IReceivePayment ReceiveUseCase;
    protected readonly IGetPayment Get;
    protected readonly IHandleLoanReply Replies;
    protected readonly IHandleLoanEvent LoanEvents;
    protected readonly ISweepSagas Sweeper;
    protected readonly IProcessRefunds RefundWorker;

    protected UseCaseTestBase()
    {
        Services = new PaymentsServices(Sagas, Payments, Refunds, LoanViews, Publisher, Alerts, Clock);
        ReceiveUseCase = Services.ReceivePayment();
        Get = Services.GetPayment();
        Replies = Services.HandleLoanReply(Inbox);
        LoanEvents = Services.HandleLoanEvent(Inbox);
        Sweeper = Services.SweepSagas(new Fakes.DirectUnitOfWork());
        RefundWorker = Services.ProcessRefunds(Gateway, new Fakes.DirectUnitOfWork());
    }

    protected static Money EurOf(string amount) => new(decimal.Parse(amount, CultureInfo.InvariantCulture), Eur);

    protected IGetPayment.View Receive(string amount) =>
        ReceiveUseCase.Execute(new IReceivePayment.Command(Loan, EurOf(amount), new DateOnly(2030, 1, 10)));

    protected static Guid CommandOf(Saga saga) => PaymentAllocationSaga.CommandId(saga.Id, Step.APPLY_TO_LOAN);

    protected static IHandleLoanReply.Applied Applied(Saga saga, string applied, string excess) =>
        new(Guid.NewGuid(), saga.Id.Value, CommandOf(saga), EurOf(applied), EurOf(excess));

    protected static IHandleLoanReply.Rejected Rejected(Saga saga, RejectionReason reason) =>
        new(Guid.NewGuid(), saga.Id.Value, CommandOf(saga), reason);
}
