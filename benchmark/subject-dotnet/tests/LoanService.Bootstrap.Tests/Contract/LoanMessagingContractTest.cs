using System.Text.Json.Nodes;
using FluentAssertions;
using LoanServicing.LoanService.Adapter.Messaging;
using LoanServicing.LoanService.Adapter.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using PactNet.Verifier;

namespace LoanServicing.LoanService.Bootstrap.Tests.Contract;

/// <summary>
/// Producer side of the messaging contracts loan-service owns, its replies on <c>loan.replies.v1</c> (ADR-0025): the real
/// application, Postgres and Kafka. A scenario hands a command to the real listener and runs the real outbox relay;
/// the verifier then gets what reached the topic and compares it with the committed pact.
/// </summary>
public sealed class LoanMessagingContractTest : IClassFixture<WebApplicationFactory<Program>>
{
    private const string Replies = "loan.replies.v1";

    private readonly ApiClient _api;
    private readonly LoanDatabase _db;
    private readonly ApplyPaymentCommandListener _listener;
    private readonly OutboxRelay _relay;
    private readonly KafkaContractMessaging _kafka = new(TestInfrastructure.KafkaBootstrapServers());

    public LoanMessagingContractTest(WebApplicationFactory<Program> factory)
    {
        _api = new ApiClient(factory.CreateClient());
        var services = factory.Services;
        _db = services.GetRequiredService<LoanDatabase>();
        _listener = services.GetRequiredService<ApplyPaymentCommandListener>();
        _relay = services.GetRequiredService<OutboxRelay>();
    }

    [Fact]
    public void the_replies_of_loan_service_satisfy_the_pact_of_payments_service()
    {
        // Rows other tests left unpublished are not this test's business.
        _db.Update("UPDATE outbox SET published_at = now() WHERE published_at IS NULL");
        var pact = new FileInfo(Path.Combine(AppContext.BaseDirectory, "pacts", "payments-service-loan-service.json"));

        using var verifier = new PactVerifier("loan-service", new PactVerifierConfig());
        verifier
            .WithMessages(scenarios =>
            {
                scenarios.Add("paymentAppliedToLoan", builder => builder
                    .WithMetadata(new { contentType = "application/json", topic = Replies })
                    .WithContent(PaymentApplied));
                scenarios.Add("paymentRejectedByLoan", builder => builder
                    .WithMetadata(new { contentType = "application/json", topic = Replies })
                    .WithContent(PaymentForUnknownLoan));
            })
            .WithFileSource(pact)
            .Verify();
    }

    /// <summary>Provider state <c>paymentApplied()</c>: a payment for an active loan is applied.</summary>
    private object PaymentApplied()
    {
        var loan = _api.Originate().GetAwaiter().GetResult();
        _api.Activate(loan).GetAwaiter().GetResult();
        return Reply(ActiveLoanCommand(ApiClient.IdOf(loan).ToString()));
    }

    /// <summary>Provider state <c>paymentForUnknownLoan()</c>: nobody knows this loan, so the payment is rejected.</summary>
    private object PaymentForUnknownLoan() => Reply(ActiveLoanCommand("0190a1b2-0000-7000-8000-0000000000c1"));

    /// <summary>Hands the command to the real listener, relays, and reads the reply envelope that reached the topic.</summary>
    private object Reply((string Envelope, string CommandId) command)
    {
        _kafka.Mark(Replies);
        _listener.OnMessage(command.Envelope);
        _relay.Poll();
        var reply = _kafka.Receive(
            Replies, TimeSpan.FromSeconds(30), value => JsonNode.Parse(value)!["data"]!["commandId"]!.GetValue<string>() == command.CommandId);
        reply.Should().NotBeNull("the reply reached " + Replies);
        return JsonNode.Parse(reply!)!;
    }

    /// <summary>What payments-service sends: the envelope, with the command in <c>data</c>.</summary>
    private static (string Envelope, string CommandId) ActiveLoanCommand(string loanId)
    {
        var commandId = Guid.NewGuid().ToString();
        var envelope = new JsonObject
        {
            ["id"] = Guid.NewGuid().ToString(),
            ["type"] = "loan.ApplyPaymentToLoan.v1",
            ["source"] = "/payments-service",
            ["subject"] = loanId,
            ["time"] = "2026-03-01T10:00:00Z",
            ["data"] = new JsonObject
            {
                ["commandId"] = commandId,
                ["sagaId"] = Guid.NewGuid().ToString(),
                ["paymentId"] = Guid.NewGuid().ToString(),
                ["loanId"] = loanId,
                ["amount"] = new JsonObject { ["amount"] = "100.00", ["currency"] = "EUR" },
                ["receivedOn"] = DateOnly.FromDateTime(DateTime.UtcNow).ToString("yyyy-MM-dd"),
            },
        };
        return (envelope.ToJsonString(), commandId);
    }
}
