using System.Text.Json.Nodes;
using Confluent.Kafka;
using FluentAssertions;
using LoanServicing.LoanService.Adapter.Messaging;
using LoanServicing.LoanService.Adapter.Persistence;
using LoanServicing.LoanService.Application.Port.In;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace LoanServicing.LoanService.Bootstrap.Tests;

/// <summary>
/// ADR-0020 / ADR-0021 against a real Postgres and a real Kafka: order per loan, at-least-once with the same
/// envelope id after a crash, and no event lost when the application stops between commit and publish.
/// The scheduled relay is idle in tests; these tests drive <see cref="OutboxRelay.Poll"/> themselves.
/// </summary>
public sealed class OutboxRelayKafkaTest : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly ApiClient _api;
    private readonly LoanDatabase _db;
    private readonly OutboxRelay _relay;
    private readonly IOutbox _outbox;
    private readonly IProducer<string, string> _kafka;
    private readonly EventEnvelopeSerializer _serializer;
    private readonly ITransactionOperations _transaction;

    public OutboxRelayKafkaTest(WebApplicationFactory<Program> factory)
    {
        _api = new ApiClient(factory.CreateClient(), factory.Services.GetRequiredService<IApplyPayment>());
        var services = factory.Services;
        _db = services.GetRequiredService<LoanDatabase>();
        _relay = services.GetRequiredService<OutboxRelay>();
        _outbox = services.GetRequiredService<IOutbox>();
        _kafka = services.GetRequiredService<IProducer<string, string>>();
        _serializer = services.GetRequiredService<EventEnvelopeSerializer>();
        _transaction = services.GetRequiredService<ITransactionOperations>();
        // Start from an empty outbox: rows other tests left unpublished are not this test's business.
        _db.Update("UPDATE outbox SET published_at = now() WHERE published_at IS NULL");
    }

    private sealed record Received(string Key, JsonNode Envelope, int Partition)
    {
        public string Type => Envelope["type"]!.GetValue<string>();

        public string Id => Envelope["id"]!.GetValue<string>();
    }

    private long Unpublished(ISet<Guid> loans) =>
        _db.Single(
            "SELECT count(*) FROM outbox WHERE published_at IS NULL AND aggregate_id = ANY(@ids)", rs => rs.GetInt64(0),
            ("ids", loans.ToArray()));

    /// <summary>Reads <c>loan.events.v1</c> from the start until <paramref name="enough"/> accepts what was received for the loans.</summary>
    private static List<Received> Consume(ISet<Guid> loans, Func<List<Received>, bool> enough)
    {
        var config = new ConsumerConfig
        {
            BootstrapServers = TestInfrastructure.KafkaBootstrapServers(),
            GroupId = "test-" + Guid.NewGuid(),
            AutoOffsetReset = AutoOffsetReset.Earliest,
            EnableAutoCommit = false,
        };
        var keys = loans.Select(l => l.ToString()).ToHashSet();
        var received = new List<Received>();
        using var consumer = new ConsumerBuilder<string, string>(config).Build();
        consumer.Subscribe(KafkaTopics.LoanEvents);
        var deadline = DateTime.UtcNow.AddSeconds(60);
        while (DateTime.UtcNow < deadline && !enough(received))
        {
            var record = consumer.Consume(TimeSpan.FromMilliseconds(500));
            if (record is not null && keys.Contains(record.Message.Key))
            {
                received.Add(new Received(record.Message.Key, JsonNode.Parse(record.Message.Value)!, record.Partition.Value));
            }
        }

        return received;
    }

    private async Task RelayUntilPublished(ISet<Guid> loans, params OutboxRelay[] relays)
    {
        var deadline = DateTime.UtcNow.AddSeconds(60);
        while (Unpublished(loans) > 0 && DateTime.UtcNow < deadline)
        {
            foreach (var r in relays)
            {
                r.Poll();
            }

            await Task.Yield();
        }

        Unpublished(loans).Should().Be(0, "unpublished outbox rows");
    }

    [Fact]
    public async Task a_loans_events_arrive_in_order_and_keyed_by_the_loan()
    {
        var loan = await _api.Originate();
        await _api.Activate(loan);
        _api.Pay(loan, "5000.00");
        await _api.Close(loan);
        var id = ApiClient.IdOf(loan);

        await RelayUntilPublished(new HashSet<Guid> { id }, _relay);
        var received = Consume(new HashSet<Guid> { id }, r => r.Count >= 5);

        // PaymentApplied and LoanPaidInFull come from one transaction, and still keep their order.
        received.Select(r => r.Type).Should().Equal(
            "loan.LoanOriginated.v1", "loan.LoanActivated.v1", "loan.PaymentApplied.v1", "loan.LoanPaidInFull.v1", "loan.LoanClosed.v1");
        received.Select(r => r.Key).Should().OnlyContain(k => k == id.ToString());
        received.Select(r => r.Partition).Should().OnlyContain(p => p == received[0].Partition);
        var envelope = received[2].Envelope;
        envelope["subject"]!.GetValue<string>().Should().Be(id.ToString());
        envelope["source"]!.GetValue<string>().Should().Be("/loan-service");
        envelope["dataschema"]!.GetValue<string>().Should().EndWith("PaymentApplied.v1.json");
        envelope["data"]!["applied"]!["amount"]!.GetValue<string>().Should().Be("1239.32");
        envelope["data"]!["excess"]!["amount"]!.GetValue<string>().Should().Be("3760.68");
    }

    [Fact]
    public async Task several_loans_relayed_by_two_relays_at_once_stay_in_order_per_loan()
    {
        var loans = new HashSet<Guid>();
        for (var i = 0; i < 6; i++)
        {
            var loan = await _api.Originate();
            await _api.Activate(loan);
            _api.Pay(loan, "100.00");
            loans.Add(ApiClient.IdOf(loan));
        }

        // A second replica: same database, same topic.
        var other = new OutboxRelay(_outbox, _kafka, _serializer, _transaction, NullLogger<OutboxRelay>.Instance);
        var runs = new[] { _relay, other }
            .Select(r => Task.Factory.StartNew(() => RelayUntilPublished(loans, r), TaskCreationOptions.LongRunning).Unwrap())
            .ToArray();
        await Task.WhenAll(runs).WaitAsync(TimeSpan.FromSeconds(90));

        var received = Consume(loans, r => r.Count >= loans.Count * 3);

        foreach (var loan in loans)
        {
            received.Where(r => r.Key == loan.ToString()).Select(r => r.Type)
                .Should().Equal(["loan.LoanOriginated.v1", "loan.LoanActivated.v1", "loan.PaymentApplied.v1"], "events of " + loan);
        }
    }

    private sealed class CrashingOutbox(IOutbox inner) : IOutbox
    {
        public IReadOnlyList<IOutbox.Message> LockBatch(int limit) => inner.LockBatch(limit);

        public void MarkPublished(Guid id) => throw new InvalidOperationException("process died after the send");

        public void RecordFailure(Guid id) => inner.RecordFailure(id);

        public int DeletePublishedBefore(DateTimeOffset cutoff) => inner.DeletePublishedBefore(cutoff);
    }

    [Fact]
    public async Task a_crash_after_the_send_but_before_marking_published_sends_again_with_the_same_id()
    {
        var loan = await _api.Originate();
        var id = ApiClient.IdOf(loan);
        var doomed = new OutboxRelay(
            new CrashingOutbox(_outbox), _kafka, _serializer, _transaction, NullLogger<OutboxRelay>.Instance);

        var act = doomed.Poll;

        act.Should().Throw<InvalidOperationException>().WithMessage("process died after the send");
        Unpublished(new HashSet<Guid> { id }).Should().Be(1, "the row is still unpublished after the crash");

        await RelayUntilPublished(new HashSet<Guid> { id }, _relay);
        var received = Consume(new HashSet<Guid> { id }, r => r.Count >= 2);

        // At-least-once, not exactly-once: the event is there twice, and the id lets a consumer tell.
        received.Should().HaveCount(2);
        received.Select(r => r.Type).Should().OnlyContain(t => t == "loan.LoanOriginated.v1");
        received[0].Id.Should().Be(received[1].Id);
    }

    [Fact]
    public async Task an_application_restarted_between_commit_and_publish_loses_nothing()
    {
        var loan = await _api.Originate();
        await _api.Activate(loan);
        var id = ApiClient.IdOf(loan);
        var loans = new HashSet<Guid> { id };
        // This application's relay is idle, so the events are committed and unpublished. Now it "dies".
        Unpublished(loans).Should().Be(2);

        var restarted = LoanServiceApplication.Build(
            ["--PORT=0", "--Loan:Outbox:Relay:InitialDelay=00:00:00", "--Loan:Outbox:Relay:Interval=00:00:00.2"]);
        await restarted.StartAsync();
        try
        {
            var received = Consume(loans, r => r.Count >= 2);

            received.Select(r => r.Type).Should().Equal("loan.LoanOriginated.v1", "loan.LoanActivated.v1");
            var deadline = DateTime.UtcNow.AddSeconds(30);
            while (Unpublished(loans) > 0 && DateTime.UtcNow < deadline)
            {
                await Task.Delay(100);
            }

            Unpublished(loans).Should().Be(0);
        }
        finally
        {
            await restarted.StopAsync();
            await restarted.DisposeAsync();
        }
    }
}
