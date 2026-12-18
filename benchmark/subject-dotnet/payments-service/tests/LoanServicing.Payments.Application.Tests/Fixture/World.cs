using LoanServicing.Payments.Application.Port.In;
using LoanServicing.Payments.Application.Port.Out;
using LoanServicing.Payments.Application.Service;
using LoanServicing.Payments.Domain.Event;
using LoanServicing.Payments.Domain.Model;
using LoanServicing.Payments.Domain.Saga;

namespace LoanServicing.Payments.Application.Tests.Fixture;

/// <summary>The application layer wired to in-memory fakes, with a clock the test moves.</summary>
public sealed class World
{
    public static readonly Currency Eur = Currency.GetInstance("EUR");
    public static readonly SagaPolicy Policy = new(TimeSpan.FromMinutes(5), 3);

    public static Money EurOf(string amount) =>
        new(decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture), Eur);

    public sealed record Issued(RefundId Id, PaymentId PaymentId, Money Amount);

    public MutableClock Clock { get; } = new();

    public InMemoryStore Store { get; } = new();

    public List<ISagaMessages.ApplyPaymentToLoan> Commands { get; } = [];

    public List<PaymentEvent> Events { get; } = [];

    public List<string> Alerts { get; } = [];

    public List<Issued> IssuedRefunds { get; } = [];

    /// <summary>How many gateway calls should fail before one succeeds.</summary>
    public int GatewayFailures { get; set; }

    public IReceivePayment Receive { get; }

    public IGetPayment Get { get; }

    public IHandleLoanReply Replies { get; }

    public ISweepSagas Sweeper { get; }

    public IIssueRefunds RefundWorker { get; }

    public World()
    {
        var messages = new RecordingMessages(Commands, Events);
        var alertSink = new RecordingAlerts(Alerts);
        var gateway = new FakeGateway(this);
        var unitOfWork = new DirectUnitOfWork(Store);
        Receive = new ReceivePaymentService(Store, Store, Store, messages, alertSink, unitOfWork, Clock, Policy);
        Get = new GetPaymentService(Store, Store, Store);
        Replies = new HandleLoanReplyService(Store, Store, Store, messages, alertSink, unitOfWork, Clock, Policy);
        Sweeper = new SweepSagasService(Store, Store, Store, messages, alertSink, unitOfWork, Clock, Policy);
        RefundWorker = new IssueRefundsService(Store, Store, Store, messages, gateway, alertSink, unitOfWork, Clock, Policy);
    }

    public SagaId OnlySagaId() => Store.Sagas.Keys.First();

    private sealed class RecordingMessages(List<ISagaMessages.ApplyPaymentToLoan> commands, List<PaymentEvent> events)
        : ISagaMessages
    {
        public void SendApplyPayment(ISagaMessages.ApplyPaymentToLoan command) => commands.Add(command);

        public void Publish(PaymentEvent paymentEvent) => events.Add(paymentEvent);
    }

    private sealed class RecordingAlerts(List<string> alerts) : ISagaAlerts
    {
        public void SagaFailed(SagaId sagaId, PaymentId paymentId, string reason) => alerts.Add($"{sagaId}: {reason}");
    }

    // Idempotent by refund id, like a real gateway.
    private sealed class FakeGateway(World world) : IRefundGateway
    {
        public void Issue(RefundId id, PaymentId paymentId, Money amount)
        {
            if (world.GatewayFailures > 0)
            {
                world.GatewayFailures--;
                throw new InvalidOperationException("gateway is down");
            }

            if (world.IssuedRefunds.All(i => i.Id != id))
            {
                world.IssuedRefunds.Add(new Issued(id, paymentId, amount));
            }
        }
    }
}
