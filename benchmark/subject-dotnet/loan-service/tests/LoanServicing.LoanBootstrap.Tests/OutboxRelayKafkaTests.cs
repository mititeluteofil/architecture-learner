using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Confluent.Kafka;
using FluentAssertions;
using Json.Schema;
using LoanServicing.LoanApplication.Port.In;
using LoanServicing.LoanDomain.Model;
using Microsoft.Extensions.DependencyInjection;

namespace LoanServicing.LoanBootstrap.Tests;

/// <summary>
/// The running relay (ADR-0020, ADR-0021) against a real Kafka broker. The factory is disposed afterwards: a service that
/// kept running would keep relaying the shared database and steal rows from later tests.
/// </summary>
public sealed class OutboxRelayKafkaTests : IDisposable
{
    private static readonly string Schemas = Path.Combine(AppContext.BaseDirectory, "contracts", "events", "loan");

    private readonly LoanServiceFactory _factory;
    private readonly HttpClient _client;

    public OutboxRelayKafkaTests()
    {
        _factory = new LoanServiceFactory(new Dictionary<string, string>
        {
            ["loan.messaging.enabled"] = "true",
            ["loan.outbox.relay.interval"] = "PT0.1S",
            ["KAFKA_BOOTSTRAP_SERVERS"] = KafkaSupport.BootstrapServers,
        });
        _client = _factory.CreateClient();
    }

    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
    }

    private async Task<HttpResponseMessage> Post(string path, string? key, string? body)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path);
        if (body is not null)
        {
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        }

        if (key is not null)
        {
            request.Headers.TryAddWithoutValidation("Idempotency-Key", key);
        }

        return await _client.SendAsync(request);
    }

    /// <summary>Originate, activate and pay twice; returns the loan id.</summary>
    private async Task<string> Lifecycle()
    {
        string originate = $$"""
            {"borrowerId":"{{Guid.NewGuid()}}","principal":{"amount":"1000.00","currency":"EUR"},
             "annualInterestRatePercent":"12","termMonths":3,"firstDueDate":"{{DateOnly.FromDateTime(DateTime.UtcNow).AddMonths(1):yyyy-MM-dd}}"}
            """;
        HttpResponseMessage created = await Post("/v1/loans", Guid.NewGuid().ToString(), originate);
        string location = created.Headers.Location!.OriginalString;
        await Post(location + "/activation", null, null);
        // P6: payments no longer come in over HTTP; the use case is what the command handler runs.
        string loanId = JsonNode.Parse(await created.Content.ReadAsStringAsync())!["id"]!.GetValue<string>();
        var id = new LoanId(Guid.Parse(loanId));
        var hundred = new Money(100.00m, Currency.GetInstance("EUR"));
        var applyPayment = _factory.Services.GetRequiredService<IApplyPayment>();
        applyPayment.Execute(new IApplyPayment.Command(id, PaymentId.NewId(), hundred));
        applyPayment.Execute(new IApplyPayment.Command(id, PaymentId.NewId(), hundred));
        return loanId;
    }

    [Fact]
    public async Task events_arrive_in_order_per_loan_on_one_partition_keyed_by_loan_id()
    {
        string[] loanIds = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => Task.Run(Lifecycle)));
        var loans = loanIds.ToHashSet();

        List<ConsumeResult<string, string>> all = KafkaSupport.Consume(
            records => records.Count(r => loans.Contains(r.Message.Key)) >= 12, TimeSpan.FromSeconds(60));
        SortedDictionary<string, List<ConsumeResult<string, string>>> byLoan = new(
            all.Where(r => loans.Contains(r.Message.Key)).GroupBy(r => r.Message.Key).ToDictionary(g => g.Key, g => g.ToList()), StringComparer.Ordinal);

        byLoan.Keys.Should().BeEquivalentTo(loans);
        foreach ((string loan, List<ConsumeResult<string, string>> records) in byLoan)
        {
            records.Select(r => KafkaSupport.Envelope(r)["type"]!.GetValue<string>()).Should().Equal(
                "loan.LoanOriginated.v1", "loan.LoanActivated.v1", "loan.PaymentApplied.v1", "loan.PaymentApplied.v1");
            records.Select(r => r.Partition.Value).Distinct().Should().HaveCount(1);
            List<DateTimeOffset> times = records
                .Select(r => DateTimeOffset.Parse(KafkaSupport.Envelope(r)["time"]!.GetValue<string>(), CultureInfo.InvariantCulture)).ToList();
            times.Should().BeInAscendingOrder();
            foreach (ConsumeResult<string, string> record in records)
            {
                JsonNode envelope = KafkaSupport.Envelope(record);
                envelope["subject"]!.GetValue<string>().Should().Be(loan);
                envelope["source"]!.GetValue<string>().Should().Be("/loan-service");
                string type = envelope["type"]!.GetValue<string>()["loan.".Length..];
                JsonSchema schema = JsonSchema.FromText(File.ReadAllText(Path.Combine(Schemas, type + ".json")));
                schema.Evaluate(envelope["data"], new EvaluationOptions { OutputFormat = OutputFormat.List, RequireFormatValidation = true })
                    .IsValid.Should().BeTrue(record.Message.Value);
            }
        }

        KafkaSupport.PartitionCount().Should().Be(6);

        var db = new TestDb(TestPostgres.DataSource());
        foreach (string loan in loans)
        {
            DateTime deadline = DateTime.UtcNow.AddSeconds(20);
            while (db.Count("SELECT count(*) FROM outbox WHERE aggregate_id = $1 AND published_at IS NULL", Guid.Parse(loan)) > 0 && DateTime.UtcNow < deadline)
            {
                await Task.Delay(100);
            }

            db.Count("SELECT count(*) FROM outbox WHERE aggregate_id = $1 AND published_at IS NOT NULL", Guid.Parse(loan)).Should().Be(4);
        }
    }
}
