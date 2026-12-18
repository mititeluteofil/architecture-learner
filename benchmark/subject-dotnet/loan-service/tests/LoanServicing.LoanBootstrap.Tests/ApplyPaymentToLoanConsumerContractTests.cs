using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using Confluent.Kafka;
using FluentAssertions;
using LoanServicing.LoanBootstrap.Tests.Contract;

namespace LoanServicing.LoanBootstrap.Tests;

/// <summary>
/// loan-service as the consumer of <c>loan.commands.v1</c> (ADR-0025): the example side of payments-service's command
/// contract is sent to the real listener, with the contract's example loan replaced by a real active one.
/// </summary>
public sealed class ApplyPaymentToLoanConsumerContractTests : IDisposable
{
    private readonly LoanServiceFactory _factory = new(new Dictionary<string, string>
    {
        ["loan.messaging.enabled"] = "true",
        ["loan.outbox.relay.interval"] = "PT0.1S",
        ["loan.messaging.retry.initial-interval"] = "PT0.05S",
        ["loan.messaging.retry.max-interval"] = "PT0.2S",
        ["KAFKA_BOOTSTRAP_SERVERS"] = KafkaSupport.BootstrapServers,
    });

    private readonly HttpClient _client;

    public ApplyPaymentToLoanConsumerContractTests()
    {
        _client = _factory.CreateClient();
    }

    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
    }

    private async Task<HttpResponseMessage> Post(string path, string? body)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path);
        if (body is not null)
        {
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        }

        request.Headers.TryAddWithoutValidation("Idempotency-Key", Guid.NewGuid().ToString());
        return await _client.SendAsync(request);
    }

    private async Task<string> ActiveLoan()
    {
        string originate = $$"""
            {"borrowerId":"{{Guid.NewGuid()}}","principal":{"amount":"1000.00","currency":"EUR"},
             "annualInterestRatePercent":"12","termMonths":3,"firstDueDate":"{{DateOnly.FromDateTime(DateTime.UtcNow).AddMonths(1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}}"}
            """;
        HttpResponseMessage created = await Post("/v1/loans", originate);
        await Post(created.Headers.Location!.OriginalString + "/activation", null);
        return JsonNode.Parse(await created.Content.ReadAsStringAsync())!["id"]!.GetValue<string>();
    }

    private static bool IsReplyTo(ConsumeResult<string, string> record, string commandId)
    {
        try
        {
            return KafkaSupport.Envelope(record)["data"]?["commandId"]?.GetValue<string>() == commandId;
        }
        catch (Exception e) when (e is System.Text.Json.JsonException or InvalidOperationException or NullReferenceException)
        {
            return false;
        }
    }

    [Fact]
    public async Task the_command_contract_is_applied_and_answered()
    {
        string loanId = await ActiveLoan();
        JsonObject command = PactFiles.ExampleMessage("loan-service-payments-service.json", "apply_payment_to_loan");
        command["subject"] = loanId;
        command["data"]!["loanId"] = loanId;
        string commandId = command["data"]!["commandId"]!.GetValue<string>();

        KafkaSupport.Send("loan.commands.v1", loanId, command.ToJsonString());

        List<ConsumeResult<string, string>> replies = KafkaSupport.Consume("loan.replies.v1",
            found => found.Any(r => IsReplyTo(r, commandId)), TimeSpan.FromSeconds(60));
        JsonNode reply = KafkaSupport.Envelope(replies.First(r => IsReplyTo(r, commandId)));

        reply["type"]!.GetValue<string>().Should().Be("loan.PaymentAppliedToLoan.v1");
        reply["data"]!["loanId"]!.GetValue<string>().Should().Be(loanId);
        reply["data"]!["applied"]!["amount"]!.GetValue<string>().Should().Be("400.00");
        reply["data"]!["sagaId"]!.GetValue<string>().Should().Be(command["data"]!["sagaId"]!.GetValue<string>());
    }
}
