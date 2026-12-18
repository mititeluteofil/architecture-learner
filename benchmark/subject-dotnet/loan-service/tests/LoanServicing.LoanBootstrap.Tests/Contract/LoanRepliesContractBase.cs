using System.Text.Json.Nodes;
using LoanServicing.LoanApplication.Port.In;
using LoanServicing.LoanDomain.Model;
using Microsoft.Extensions.DependencyInjection;

namespace LoanServicing.LoanBootstrap.Tests.Contract;

/// <summary>
/// Base of the producer verification for <c>contracts/pact/payments-service-loan-service.json</c> (ADR-0025): loan-service
/// is the producer of <c>loan.replies.v1</c>. Each trigger delivers a command to the real handler; the reply goes through
/// the database, the outbox and the relay to <see cref="CapturingMessaging"/>, where it is received and handed to the verifier.
/// </summary>
public abstract class LoanRepliesContractBase : IDisposable
{
    private static readonly Currency Eur = Currency.GetInstance("EUR");
    private const string Replies = "loan.replies.v1";

    private readonly CapturingMessaging _messaging = new();
    private readonly LoanServiceFactory _factory;

    protected LoanRepliesContractBase()
    {
        _factory = new LoanServiceFactory(
            new Dictionary<string, string>
            {
                ["loan.messaging.enabled"] = "true",
                ["loan.outbox.relay.interval"] = "PT0.1S",
                ["spring.kafka.admin.auto-create"] = "false",
                ["spring.kafka.listener.auto-startup"] = "false",
            },
            services => services.AddSingleton<LoanServicing.LoanAdapterMessaging.IEventSender>(_messaging));
        // The host starts, and so the relay with it, once the first client is made.
        _factory.CreateClient().Dispose();
    }

    public void Dispose() => _factory.Dispose();

    private LoanId NewLoan(bool activate)
    {
        Loan loan = _factory.Services.GetRequiredService<IOriginateLoan>().Execute(new IOriginateLoan.Command(
            new BorrowerId(Guid.NewGuid()), new Money(1000.00m, Eur), new InterestRate(12m), new Term(3),
            DateOnly.FromDateTime(DateTime.UtcNow).AddMonths(1)));
        if (activate)
        {
            _factory.Services.GetRequiredService<IActivateLoan>().Execute(new IActivateLoan.Command(loan.Id));
        }

        return loan.Id;
    }

    private void Command(LoanId loan, string amount) =>
        _factory.Services.GetRequiredService<IHandleApplyPaymentCommand>().Handle(new IHandleApplyPaymentCommand.Command(
            Guid.NewGuid(), Guid.NewGuid(), PaymentId.NewId(), loan, new Money(decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture), Eur)));

    /// <summary>Trigger of <c>payment_applied_to_loan</c>: more than the loan can take, so there is an excess.</summary>
    protected void PaymentIsAppliedWithExcess() => Command(NewLoan(true), "5000.00");

    /// <summary>Trigger of <c>payment_rejected_by_loan</c>: a draft loan takes no payments (LOAN_CLOSED).</summary>
    protected void PaymentIsRejected() => Command(NewLoan(false), "100.00");

    /// <summary>The reply that reached the replies topic, as the envelope JSON the verifier matches.</summary>
    protected JsonNode ReceiveReply()
    {
        (string Key, string Value)? message = _messaging.Receive(Replies);
        return message is null
            ? throw new InvalidOperationException("no message arrived on " + Replies)
            : JsonNode.Parse(message.Value.Value)!;
    }
}
