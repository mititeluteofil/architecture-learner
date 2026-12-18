using System.Globalization;
using Confluent.Kafka;
using FluentAssertions;
using LoanServicing.LoanApplication.Port.Out;
using static LoanServicing.LoanApplication.Port.Out.IOutboxStore;

namespace LoanServicing.LoanAdapterMessaging.Tests;

public class OutboxRelayTests
{
    private sealed class FakeStore(IReadOnlyList<OutboxMessage> pending) : IOutboxStore
    {
        internal List<Guid> Published { get; } = [];

        internal List<Guid> Failed { get; } = [];

        internal int RequestedLimit { get; private set; }

        public void RelayBatch(int limit, BatchHandler handler)
        {
            RequestedLimit = limit;
            handler(pending, new Recorder(this));
        }

        public int DeletePublishedBefore(DateTimeOffset cutoff) => 0;

        private sealed class Recorder(FakeStore store) : IOutcomes
        {
            public void Published(Guid messageId) => store.Published.Add(messageId);

            public void Failed(Guid messageId) => store.Failed.Add(messageId);
        }
    }

    private sealed class BrokenStore : IOutboxStore
    {
        public void RelayBatch(int limit, BatchHandler handler) => throw new InvalidOperationException("db down");

        public int DeletePublishedBefore(DateTimeOffset cutoff) => 0;
    }

    private sealed class LambdaSender(Action<string, string, string> send) : IEventSender
    {
        public void Send(string topic, string key, string value) => send(topic, key, value);
    }

    private sealed record Sent(string Topic, string Key, string Value);

    private readonly List<Sent> _sent = [];
    private readonly EventEnvelopeSerializer _serializer = new();

    private readonly Guid _loanA = Guid.NewGuid();
    private readonly Guid _loanB = Guid.NewGuid();
    private readonly OutboxMessage _a1;
    private readonly OutboxMessage _a2;
    private readonly OutboxMessage _b1;

    public OutboxRelayTests()
    {
        _a1 = Message(_loanA, 1);
        _a2 = Message(_loanA, 2);
        _b1 = Message(_loanB, 3);
    }

    private static OutboxMessage Message(Guid loan, int second) => new(
        Guid.NewGuid(), "loan", loan, "loan.LoanActivated.v1", "{\"loanId\":\"" + loan + "\"}",
        DateTimeOffset.Parse("2024-05-01T10:00:00Z", CultureInfo.InvariantCulture).AddSeconds(second), 0);

    private OutboxRelay Relay(IOutboxStore store, IEventSender sender) => new(store, sender, _serializer, KafkaTopics.LoanEvents);

    private IEventSender Recording() => new LambdaSender((topic, key, value) => _sent.Add(new Sent(topic, key, value)));

    [Fact]
    public void sends_in_order_keyed_by_loan_and_marks_published()
    {
        var store = new FakeStore([_a1, _b1, _a2]);

        Relay(store, Recording()).Relay();

        store.RequestedLimit.Should().Be(100);
        store.Published.Should().Equal(_a1.Id, _b1.Id, _a2.Id);
        store.Failed.Should().BeEmpty();
        _sent.Select(s => s.Topic).Should().OnlyContain(t => t == "loan.events.v1");
        _sent.Select(s => s.Key).Should().Equal(_loanA.ToString(), _loanB.ToString(), _loanA.ToString());
        _sent[0].Value.Should().Be(_serializer.Serialize(_a1));
    }

    [Fact]
    public void a_failed_send_counts_an_attempt_and_holds_back_that_loans_later_events_only()
    {
        var store = new FakeStore([_a1, _b1, _a2]);
        var failsForA = new LambdaSender((topic, key, value) =>
        {
            if (key == _loanA.ToString())
            {
                throw new KafkaException(ErrorCode.MsgSizeTooLarge);
            }

            _sent.Add(new Sent(topic, key, value));
        });

        Relay(store, failsForA).Relay();

        store.Failed.Should().Equal(_a1.Id);
        store.Published.Should().Equal(_b1.Id);
    }

    [Fact]
    public void a_broker_outage_stops_the_batch()
    {
        var store = new FakeStore([_a1, _b1, _a2]);

        Relay(store, new LambdaSender((_, _, _) => throw new AggregateException(new KafkaException(ErrorCode.Local_MsgTimedOut)))).Relay();

        store.Failed.Should().Equal(_a1.Id);
        store.Published.Should().BeEmpty();
    }

    [Fact]
    public void a_store_failure_does_not_escape_the_scheduler()
    {
        FluentActions.Invoking(() => Relay(new BrokenStore(), Recording()).Relay()).Should().NotThrow();

        _sent.Should().BeEmpty();
    }

    [Fact]
    public void the_loan_events_topic_has_six_partitions()
    {
        KafkaTopics.LoanEventsTopic().Name.Should().Be("loan.events.v1");
        KafkaTopics.LoanEventsTopic().NumPartitions.Should().Be(6);
    }
}
