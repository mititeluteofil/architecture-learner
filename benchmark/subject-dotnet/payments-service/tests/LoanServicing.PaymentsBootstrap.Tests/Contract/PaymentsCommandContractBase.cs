using System.Text.Json.Nodes;
using LoanServicing.PaymentsAdapterMessaging;
using LoanServicing.PaymentsApplication.Port.In;
using LoanServicing.PaymentsDomain.Model;
using Microsoft.Extensions.DependencyInjection;

namespace LoanServicing.PaymentsBootstrap.Tests.Contract;

/// <summary>
/// Base of the producer verification for <c>contracts/pact/loan-service-payments-service.json</c> (ADR-0025):
/// payments-service is the producer of <c>loan.commands.v1</c>. Each trigger runs the real use case; the relay delivers
/// the outbox row to <see cref="CapturingMessaging"/>, where it is received and handed to the verifier.
/// </summary>
public abstract class PaymentsCommandContractBase : IDisposable
{
    private const string Commands = "loan.commands.v1";

    private readonly CapturingMessaging _messaging = new();
    private readonly PaymentsServiceFactory _factory;

    protected PaymentsCommandContractBase()
    {
        _factory = new PaymentsServiceFactory(
            new Dictionary<string, string>
            {
                ["payments.messaging.enabled"] = "true",
                ["payments.sagas.scheduling.enabled"] = "false",
                ["payments.outbox.relay.interval"] = "PT0.1S",
                ["spring.kafka.admin.auto-create"] = "false",
                ["spring.kafka.listener.auto-startup"] = "false",
            },
            services => services.AddSingleton<IEventSender>(_messaging));
        // The host starts, and so the relay with it, once the first client is made.
        _factory.CreateClient().Dispose();
    }

    public void Dispose() => _factory.Dispose();

    /// <summary>Trigger of <c>apply_payment_to_loan</c>: a payment of 400.00 EUR for the contract's loan.</summary>
    protected void PaymentIsReceived()
    {
        _messaging.Clear();
        _factory.Services.GetRequiredService<IReceivePayment>().Execute(new IReceivePayment.Command(
            new LoanId(Guid.Parse("0190a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b")),
            new Money(400.00m, Currency.GetInstance("EUR")), new DateOnly(2030, 1, 10)));
    }

    /// <summary>The command that reached the commands topic, as the envelope JSON the verifier matches.</summary>
    protected JsonNode ReceiveCommand()
    {
        (string Key, string Value)? message = _messaging.Receive(Commands);
        return message is null
            ? throw new InvalidOperationException("no message arrived on " + Commands)
            : JsonNode.Parse(message.Value.Value)!;
    }
}
