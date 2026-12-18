using LoanServicing.PaymentsService.Application.Port.In;
using LoanServicing.PaymentsService.Application.Service;
using LoanServicing.PaymentsService.Application.Testing;
using LoanServicing.PaymentsService.Domain.Model;
using LoanServicing.PaymentsService.Domain.Saga;
using Microsoft.Extensions.Logging.Abstractions;

namespace LoanServicing.PaymentsService.Application.Tests.Service;

/// <summary>All fakes and all services of the context, wired as bootstrap wires them (minus the transactions).</summary>
internal sealed class Fixtures
{
    public static readonly Currency Eur = Currency.Of("EUR");
    public static readonly SagaPolicy Policy = new(TimeSpan.FromMinutes(5), 3);

    public MutableClock Clock { get; } = MutableClock.At("2026-03-01T10:00:00Z");
    public InMemoryPaymentRepository Payments { get; } = new();
    public InMemorySagaRepository Sagas { get; } = new();
    public RecordingPaymentMessages Messages { get; } = new();
    public InMemoryRefundRequests Refunds { get; } = new();
    public FakeRefundGateway Gateway { get; } = new();
    public InMemoryInbox Inbox { get; } = new();
    public InMemoryLoanViews Views { get; } = new();
    public RecordingSagaAlerts Alerts { get; } = new();

    public ReceivePaymentService ReceiveService { get; }
    public GetPaymentService Get { get; }
    public HandleLoanReplyService Replies { get; }
    public SweepTimedOutSagasService Sweeper { get; }
    public IssueRequestedRefundsService RefundWorker { get; }

    public Fixtures()
    {
        ReceiveService = new ReceivePaymentService(Payments, Sagas, Messages, Refunds, Alerts, Clock, Policy);
        Get = new GetPaymentService(Payments, Sagas);
        Replies = new HandleLoanReplyService(
            Inbox, Payments, Sagas, Messages, Refunds, Alerts, Clock, Policy,
            NullLogger<HandleLoanReplyService>.Instance);
        Sweeper = new SweepTimedOutSagasService(Payments, Sagas, Messages, Refunds, Alerts, Clock, Policy);
        RefundWorker = new IssueRequestedRefundsService(
            Refunds, Gateway, Payments, Sagas, Messages, Alerts, Clock, Policy,
            NullLogger<IssueRequestedRefundsService>.Instance);
    }

    public static Money EurOf(string amount) =>
        new(decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture), Eur);

    public IGetPayment.PaymentView Receive(string amount) =>
        ReceiveService.Handle(new IReceivePayment.Command(Guid.NewGuid(), EurOf(amount), new DateOnly(2026, 3, 1)));
}
