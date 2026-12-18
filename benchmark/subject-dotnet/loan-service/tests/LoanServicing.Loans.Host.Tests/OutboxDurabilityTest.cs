using System.Text.Json.Nodes;
using Confluent.Kafka;
using Confluent.Kafka.Admin;
using FluentAssertions;
using LoanServicing.Loans.Adapter.Messaging;
using LoanServicing.Loans.Application.Port.In;
using LoanServicing.Loans.Domain.Model;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.Kafka;

namespace LoanServicing.Loans.Host.Tests;

/// <summary>
/// "Killing the app between commit and publish loses no event": the relay is off while the loan is committed (as if
/// the process died right after the commit), and the event still reaches Kafka once a relay runs.
/// </summary>
public sealed class OutboxDurabilityTest : IAsyncLifetime
{
    private readonly KafkaContainer _kafka = new KafkaBuilder("apache/kafka:3.8.0").Build();
    private LoanServiceFactory _factory = null!;

    public async Task InitializeAsync()
    {
        await _kafka.StartAsync();
        using var admin = new AdminClientBuilder(new AdminClientConfig
        {
            BootstrapServers = _kafka.GetBootstrapAddress(),
        }).Build();
        await admin.CreateTopicsAsync([KafkaTopics.LoanEvents()]);
        _factory = new BrokerFactory(_kafka.GetBootstrapAddress());
    }

    public async Task DisposeAsync()
    {
        await _factory.DisposeAsync();
        await _kafka.DisposeAsync();
    }

    private sealed class BrokerFactory(string bootstrapServers) : LoanServiceFactory(bootstrapServers);

    [Fact]
    public void AnEventCommittedWhileTheRelayIsOffStillReachesKafkaOnceTheRelayRuns()
    {
        var originate = _factory.Services.GetRequiredService<IOriginateLoan>();
        var relay = _factory.Services.GetRequiredService<OutboxRelay>();
        var id = originate.Originate(new IOriginateLoan.Command(new BorrowerId(Guid.NewGuid()),
            new Money(2500m, Currency.GetInstance("EUR")), new InterestRate(4m), new Term(24),
            DateOnly.FromDateTime(DateTime.Now).AddMonths(1)));

        // Committed, not yet relayed: the row is the only trace of the event.
        Count(id, published: false).Should().Be(1);
        Read(id, TimeSpan.FromSeconds(2)).Should().BeEmpty("nothing is published while the relay is off");

        relay.Poll();

        var records = Read(id, TimeSpan.FromSeconds(30));
        records.Should().HaveCount(1);
        var envelope = JsonNode.Parse(records[0].Message.Value)!;
        records[0].Topic.Should().Be("loan.events.v1");
        records[0].Message.Key.Should().Be(id.ToString());
        envelope["type"]!.GetValue<string>().Should().Be("loan.LoanOriginated.v1");
        envelope["subject"]!.GetValue<string>().Should().Be(id.ToString());
        envelope["data"]!["loanId"]!.GetValue<string>().Should().Be(id.ToString());
        Count(id, published: true).Should().Be(1);
    }

    private long Count(LoanId id, bool published) => _factory.Db.Query(
        "SELECT count(*) FROM outbox WHERE aggregate_id = @id AND published_at IS " + (published ? "NOT NULL" : "NULL"),
        r => r.GetInt64(0), ("id", id.Value)).Single();

    private List<ConsumeResult<string, string>> Read(LoanId id, TimeSpan wait)
    {
        var found = new List<ConsumeResult<string, string>>();
        using var consumer = new ConsumerBuilder<string, string>(new ConsumerConfig
        {
            BootstrapServers = _kafka.GetBootstrapAddress(),
            GroupId = "durability-" + Guid.NewGuid(),
            AutoOffsetReset = AutoOffsetReset.Earliest,
        }).Build();
        consumer.Subscribe(KafkaTopics.LoanEventsName);
        var deadline = DateTime.UtcNow + wait;
        while (DateTime.UtcNow < deadline && found.Count == 0)
        {
            var result = consumer.Consume(TimeSpan.FromMilliseconds(500));
            if (result is not null && result.Message.Key == id.ToString())
            {
                found.Add(result);
            }
        }

        return found;
    }
}
