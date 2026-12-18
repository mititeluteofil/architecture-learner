using System.Text;
using System.Text.Json.Nodes;
using Confluent.Kafka;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;

namespace LoanServicing.Loans.Adapter.Messaging.Tests;

[Collection(KafkaCollection.Name)]
public sealed class OutboxRelayTest : IDisposable
{
    private readonly KafkaFixture _kafka;
    private readonly InMemoryOutbox _outbox = new();
    private readonly EventEnvelopeSerializer _envelopes = new();
    private readonly List<IDisposable> _disposables = [];

    public OutboxRelayTest(KafkaFixture kafka) => _kafka = kafka;

    public void Dispose()
    {
        foreach (var disposable in _disposables)
        {
            disposable.Dispose();
        }
    }

    private IProducer<string, string> Track(IProducer<string, string> producer)
    {
        _disposables.Add(producer);
        return producer;
    }

    private OutboxRelay Relay() => Relay(Track(_kafka.Producer()), TimeSpan.FromSeconds(10));

    private OutboxRelay Relay(IProducer<string, string> producer, TimeSpan timeout) =>
        new(_outbox, _envelopes, producer, timeout, NullLogger<OutboxRelay>.Instance);

    private InMemoryOutbox.Row Add(Guid loan, string type, int sequence) =>
        _outbox.Add(loan, type, $"{{\"loanId\":\"{loan}\",\"sequence\":{sequence}}}",
            DateTimeOffset.UtcNow.AddMilliseconds(sequence));

    [Fact]
    public void EventsArriveInOrderPerLoan()
    {
        Guid a = Guid.NewGuid(), b = Guid.NewGuid(), c = Guid.NewGuid();
        var sequence = 0;
        for (var round = 0; round < 5; round++)
        {
            foreach (var loan in new[] { a, b, c })
            {
                Add(loan, "loan.PaymentApplied.v1", sequence++);
            }
        }

        Relay().Poll();

        var records = _kafka.Read(new HashSet<string> { a.ToString(), b.ToString(), c.ToString() }, 15,
            TimeSpan.FromSeconds(30));
        records.Should().HaveCount(15);
        var perLoan = new Dictionary<string, List<int>>();
        foreach (var record in records)
        {
            var envelope = JsonNode.Parse(record.Message.Value)!;
            envelope["subject"]!.GetValue<string>().Should().Be(record.Message.Key);
            if (!perLoan.TryGetValue(record.Message.Key, out var sequences))
            {
                perLoan[record.Message.Key] = sequences = [];
            }

            sequences.Add(envelope["data"]!["sequence"]!.GetValue<int>());
        }

        perLoan.Should().HaveCount(3);
        perLoan.Values.Should().AllSatisfy(sequences =>
        {
            sequences.Should().HaveCount(5).And.BeInAscendingOrder();
        });
        // Same loan, same key, so same partition.
        records.GroupBy(r => r.Message.Key).Should().AllSatisfy(group =>
            group.Select(r => r.Partition.Value).Distinct().Should().HaveCount(1));
        _outbox.Rows.Should().AllSatisfy(row => row.PublishedAt.Should().NotBeNull());
    }

    [Fact]
    public void TheRecordIsTheEnvelopeKeyedByLoanId()
    {
        var loan = Guid.NewGuid();
        var row = Add(loan, "loan.LoanActivated.v1", 0);

        Relay().Poll();

        var records = _kafka.Read(new HashSet<string> { loan.ToString() }, 1, TimeSpan.FromSeconds(30));
        records.Should().HaveCount(1);
        var envelope = JsonNode.Parse(records[0].Message.Value)!;
        envelope["id"]!.GetValue<string>().Should().Be(row.Message.Id.ToString());
        envelope["type"]!.GetValue<string>().Should().Be("loan.LoanActivated.v1");
        envelope["source"]!.GetValue<string>().Should().Be("/loan-service");
        envelope["dataschema"]!.GetValue<string>().Should().Be("contracts/events/loan/LoanActivated.v1.json");
        records[0].Topic.Should().Be("loan.events.v1");
        Encoding.UTF8.GetString(records[0].Message.Headers.GetLastBytes("ce_id"))
            .Should().Be(row.Message.Id.ToString());
        Encoding.UTF8.GetString(records[0].Message.Headers.GetLastBytes("ce_type")).Should().Be("loan.LoanActivated.v1");
    }

    /// <summary>At-least-once (ADR-0020): the broker acked, the process died before the mark, so the next poll resends.</summary>
    [Fact]
    public void ACrashAfterSendingButBeforeMarkingProducesADuplicate()
    {
        var loan = Guid.NewGuid();
        var row = Add(loan, "loan.LoanOriginated.v1", 0);
        var relay = Relay();
        _outbox.CrashBeforeMark = true;
        var producer = Track(_kafka.Producer());

        // What the relay does, but without the Poll() safety net that swallows the crash.
        var crash = () => _outbox.RelayBatch(100, message => RelayOnce(producer, message));
        crash.Should().Throw<InvalidOperationException>();
        row.PublishedAt.Should().BeNull();

        _outbox.CrashBeforeMark = false;
        relay.Poll();

        row.PublishedAt.Should().NotBeNull();
        var records = _kafka.Read(new HashSet<string> { loan.ToString() }, 2, TimeSpan.FromSeconds(30));
        records.Should().HaveCount(2, "the same event is on the topic twice");
        records.Select(r => JsonNode.Parse(r.Message.Value)!["id"]!.GetValue<string>())
            .Should().OnlyContain(id => id == row.Message.Id.ToString());
    }

    [Fact]
    public void AFailedSendIncrementsAttemptsAndStopsTheBatch()
    {
        var loan = Guid.NewGuid();
        var first = Add(loan, "loan.LoanOriginated.v1", 0);
        var second = Add(loan, "loan.LoanActivated.v1", 1);
        var unreachableProducer = Track(new ProducerBuilder<string, string>(new ProducerConfig
        {
            BootstrapServers = "localhost:1",
            MessageTimeoutMs = 3000,
        }).Build());
        var unreachable = Relay(unreachableProducer, TimeSpan.FromSeconds(2));

        unreachable.Poll();

        first.Attempts.Should().Be(1);
        second.Attempts.Should().Be(0);
        first.PublishedAt.Should().BeNull();
        second.PublishedAt.Should().BeNull();
        _outbox.HandlerCalls.Should().Be(1, "the batch stopped at the first failure");

        Relay().Poll();

        first.PublishedAt.Should().NotBeNull();
        second.PublishedAt.Should().NotBeNull();
    }

    private void RelayOnce(IProducer<string, string> producer, OutboxMessage message)
    {
        var value = _envelopes.Envelope(message.Id, message.EventType, message.AggregateId, message.OccurredAt,
            message.Payload);
        producer.ProduceAsync(KafkaTopics.LoanEventsName,
            new Message<string, string> { Key = message.AggregateId.ToString(), Value = value })
            .Wait(TimeSpan.FromSeconds(10)).Should().BeTrue();
    }
}
