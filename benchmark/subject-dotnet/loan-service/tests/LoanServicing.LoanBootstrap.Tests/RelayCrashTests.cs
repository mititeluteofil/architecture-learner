using Confluent.Kafka;
using FluentAssertions;
using LoanServicing.LoanAdapterMessaging;
using LoanServicing.LoanApplication.Port.In;
using LoanServicing.LoanApplication.Port.Out;
using LoanServicing.LoanDomain.Model;
using Microsoft.Extensions.DependencyInjection;
using static LoanServicing.LoanApplication.Port.Out.IOutboxStore;

namespace LoanServicing.LoanBootstrap.Tests;

/// <summary>
/// At-least-once (ADR-0020): if the relay dies after a send but before the batch commits, the event is sent again
/// with the same envelope <c>id</c>. This test documents that duplicate; consumers dedupe on <c>id</c> (ADR-0024).
/// </summary>
public sealed class RelayCrashTests : IDisposable
{
    /// <summary>The "process" dies once the whole batch was sent: the transaction never commits.</summary>
    private sealed class DyingAfterSend(IOutboxStore inner) : IOutboxStore
    {
        public void RelayBatch(int limit, BatchHandler handler) =>
            inner.RelayBatch(limit, (messages, outcomes) =>
            {
                handler(messages, outcomes);
                throw new InvalidOperationException("crash after send, before commit");
            });

        public int DeletePublishedBefore(DateTimeOffset cutoff) => inner.DeletePublishedBefore(cutoff);
    }

    private readonly LoanServiceFactory _factory = new();
    private readonly TestDb _db = new(TestPostgres.DataSource());

    public RelayCrashTests()
    {
        _db.Execute("TRUNCATE outbox");
        KafkaSupport.CreateTopic(KafkaTopics.Partitions);
    }

    public void Dispose() => _factory.Dispose();

    [Fact]
    public void a_crash_after_sending_but_before_marking_published_gives_a_duplicate_with_the_same_id()
    {
        Loan loan = _factory.Services.GetRequiredService<IOriginateLoan>().Execute(new IOriginateLoan.Command(
            new BorrowerId(Guid.NewGuid()), new Money(500.00m, Currency.GetInstance("EUR")), InterestRate.OfPercent("5"), new Term(2),
            DateOnly.FromDateTime(DateTime.UtcNow).AddMonths(1)));
        string loanId = loan.Id.ToString();
        var store = _factory.Services.GetRequiredService<IOutboxStore>();

        using IProducer<string, string> producer = new ProducerBuilder<string, string>(new ProducerConfig
        {
            BootstrapServers = KafkaSupport.BootstrapServers,
            Acks = Acks.All,
            Partitioner = Partitioner.Murmur2Random,
        }).Build();
        var sender = new KafkaEventSender(producer);
        var serializer = new EventEnvelopeSerializer();

        new OutboxRelay(new DyingAfterSend(store), sender, serializer, KafkaTopics.LoanEvents).Relay();
        _db.Count("SELECT count(*) FROM outbox WHERE aggregate_id = $1 AND published_at IS NULL", loan.Id.Value).Should().Be(1);

        // The restarted relay finds the row still unpublished and sends it again.
        new OutboxRelay(store, sender, serializer, KafkaTopics.LoanEvents).Relay();
        _db.Count("SELECT count(*) FROM outbox WHERE aggregate_id = $1 AND published_at IS NOT NULL", loan.Id.Value).Should().Be(1);

        var received = KafkaSupport.Consume(records => records.Count(r => r.Message.Key == loanId) >= 2, TimeSpan.FromSeconds(60));
        var envelopes = received.Where(r => r.Message.Key == loanId).Select(KafkaSupport.Envelope).ToList();

        envelopes.Should().HaveCount(2);
        envelopes[0]["id"]!.GetValue<string>().Should().Be(envelopes[1]["id"]!.GetValue<string>());
        envelopes.Select(e => e["type"]!.GetValue<string>()).Should().OnlyContain(t => t == "loan.LoanOriginated.v1");
    }
}
