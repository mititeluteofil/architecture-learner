using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using FluentAssertions;
using LoanServicing.PaymentsBootstrap.Tests.Contract;

namespace LoanServicing.PaymentsBootstrap.Tests;

/// <summary>
/// payments-service as the consumer of <c>loan.replies.v1</c> (ADR-0025): the example side of the loan-service's reply
/// contracts is fed to the real listener, with the ids of a real saga put in place of the contract's examples. The
/// service is disposed afterwards (the counterpart of <c>@DirtiesContext(AFTER_CLASS)</c>).
/// </summary>
public sealed class LoanRepliesConsumerContractTests : IClassFixture<LoanRepliesConsumerContractTests.Service>
{
    private const string Pact = "payments-service-loan-service.json";

    /// <summary>The running service, shared by the tests of the class.</summary>
    public sealed class Service : IDisposable
    {
        internal PaymentsServiceFactory Factory { get; } = new(new Dictionary<string, string>
        {
            ["payments.messaging.enabled"] = "true",
            ["payments.sagas.scheduling.enabled"] = "true",
            ["payments.sagas.refund-interval"] = "PT0.2S",
            ["payments.outbox.relay.interval"] = "PT0.1S",
            ["KAFKA_BOOTSTRAP_SERVERS"] = KafkaSupport.BootstrapServers,
        });

        internal HttpClient Client { get; }

        public Service()
        {
            Client = Factory.CreateClient();
        }

        public void Dispose()
        {
            Client.Dispose();
            Factory.Dispose();
        }
    }

    private readonly HttpClient _client;

    public LoanRepliesConsumerContractTests(Service service)
    {
        _client = service.Client;
    }

    private async Task<JsonNode> Accept(string loanId, string amount)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/v1/payments")
        {
            Content = new StringContent(
                "{\"loanId\":\"" + loanId + "\",\"amount\":{\"amount\":\"" + amount + "\",\"currency\":\"EUR\"}}",
                Encoding.UTF8, "application/json"),
        };
        request.Headers.TryAddWithoutValidation("Idempotency-Key", Guid.NewGuid().ToString());
        HttpResponseMessage response = await _client.SendAsync(request);
        response.StatusCode.Should().Be(HttpStatusCode.Accepted);
        return JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
    }

    private async Task<string> Status(string paymentId) =>
        JsonNode.Parse(await _client.GetStringAsync("/v1/payments/" + paymentId))!["status"]!.GetValue<string>();

    private async Task AwaitStatus(string paymentId, string expected)
    {
        DateTime deadline = DateTime.UtcNow + TimeSpan.FromSeconds(60);
        while (DateTime.UtcNow < deadline && await Status(paymentId) != expected)
        {
            await Task.Delay(100);
        }

        (await Status(paymentId)).Should().Be(expected);
    }

    /// <summary>The contract's example reply, addressed to the saga whose command was just sent.</summary>
    private static string Reply(string interaction, JsonNode command, string loanId)
    {
        JsonObject body = PactFiles.ExampleMessage(Pact, interaction);
        body["id"] = Guid.NewGuid().ToString();
        body["subject"] = loanId;
        JsonObject data = (JsonObject)body["data"]!;
        foreach (string id in new[] { "sagaId", "commandId", "paymentId", "loanId" })
        {
            data[id] = command["data"]![id]!.GetValue<string>();
        }

        return body.ToJsonString();
    }

    private static JsonNode CommandFor(string paymentId)
    {
        var records = KafkaSupport.Consume("loan.commands.v1",
            found => found.Any(r => PaymentOf(r) == paymentId), TimeSpan.FromSeconds(60));
        return KafkaSupport.Envelope(records.First(r => PaymentOf(r) == paymentId));
    }

    private static string PaymentOf(Confluent.Kafka.ConsumeResult<string, string> record)
    {
        try
        {
            return KafkaSupport.Envelope(record)["data"]?["paymentId"]?.GetValue<string>() ?? string.Empty;
        }
        catch (Exception e) when (e is System.Text.Json.JsonException or InvalidOperationException)
        {
            return string.Empty;
        }
    }

    [Fact]
    public async Task the_applied_reply_contract_completes_the_saga_and_refunds_the_excess()
    {
        string loan = Guid.NewGuid().ToString();
        // the contract's example: 350.00 applied, 50.00 excess, so a payment of 400.00
        string paymentId = (await Accept(loan, "400.00"))["id"]!.GetValue<string>();
        JsonNode command = CommandFor(paymentId);

        KafkaSupport.Send("loan.replies.v1", loan, Reply("payment_applied_to_loan", command, loan));

        await AwaitStatus(paymentId, "COMPLETED");
    }

    [Fact]
    public async Task the_rejected_reply_contract_compensates_the_saga()
    {
        string loan = Guid.NewGuid().ToString();
        string paymentId = (await Accept(loan, "100.00"))["id"]!.GetValue<string>();
        JsonNode command = CommandFor(paymentId);

        KafkaSupport.Send("loan.replies.v1", loan, Reply("payment_rejected_by_loan", command, loan));

        await AwaitStatus(paymentId, "REFUNDED");
    }
}
