using System.Text.Json.Nodes;
using FluentAssertions;
using LoanServicing.PaymentsService.Adapter.Messaging;
using LoanServicing.PaymentsService.Application.Port.In;
using LoanServicing.PaymentsService.Domain.Model;
using PactNet.Verifier;

namespace LoanServicing.PaymentsService.Bootstrap.Tests.Contract;

/// <summary>
/// Producer side of the messaging contracts payments-service owns, its commands on <c>loan.commands.v1</c> (ADR-0025):
/// the real application, Postgres and Kafka. A scenario runs the real use case and the real outbox relay; the verifier
/// then gets what reached the topic and compares it with the committed pact of loan-service.
/// </summary>
public sealed class PaymentsMessagingContractTest(PaymentsAppFixture app) : IClassFixture<PaymentsAppFixture>
{
    private const string Commands = "loan.commands.v1";

    private readonly KafkaContractMessaging _kafka = new(TestInfrastructure.KafkaBootstrapServers());

    [Fact]
    public void the_commands_of_payments_service_satisfy_the_pact_of_loan_service()
    {
        var pact = new FileInfo(Path.Combine(AppContext.BaseDirectory, "pacts", "loan-service-payments-service.json"));

        using var verifier = new PactVerifier("payments-service", new PactVerifierConfig());
        verifier
            .WithMessages(scenarios => scenarios.Add(
                "applyPaymentToLoan",
                builder => builder.WithMetadata(new { contentType = "application/json", topic = Commands }).WithContent(PaymentReceived)))
            .WithFileSource(pact)
            .Verify();
    }

    /// <summary>Provider state <c>paymentReceived()</c>: a payment for a loan arrives and its command is published.</summary>
    private object PaymentReceived()
    {
        _kafka.Mark(Commands);
        var payment = app.Service<IReceivePayment>().Handle(new IReceivePayment.Command(
            Guid.Parse("0190a1b2-0000-7000-8000-0000000000c1"),
            new Money(100.00m, Currency.Of("EUR")),
            new DateOnly(2026, 3, 1)));
        app.Service<OutboxRelay>().Poll();

        var paymentId = payment.PaymentId.ToString();
        var command = _kafka.Receive(
            Commands, TimeSpan.FromSeconds(30), value => JsonNode.Parse(value)!["data"]!["paymentId"]!.GetValue<string>() == paymentId);
        command.Should().NotBeNull("the command reached " + Commands);
        return JsonNode.Parse(command!)!;
    }
}
