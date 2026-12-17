using Confluent.Kafka;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace LoanServicing.LoanService.Adapter.Messaging.Tests;

public class OutboxRelayTest
{
    private readonly FakeOutbox _outbox = new();
    private readonly IProducer<string, string> _kafka = Substitute.For<IProducer<string, string>>();
    private readonly OutboxRelay _relay;
    private readonly Guid _x = Guid.NewGuid();
    private readonly Guid _y = Guid.NewGuid();

    public OutboxRelayTest()
    {
        _relay = new OutboxRelay(
            _outbox, _kafka, new EventEnvelopeSerializer(), ITransactionOperations.WithoutTransaction,
            NullLogger<OutboxRelay>.Instance);
        // Kafka acknowledges everything
        _kafka.ProduceAsync(Arg.Any<string>(), Arg.Any<Message<string, string>>(), Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromResult(new DeliveryResult<string, string>()));
    }

    private static Task<DeliveryResult<string, string>> Failed(Exception error) =>
        Task.FromException<DeliveryResult<string, string>>(error);

    private static ProduceException<string, string> Produce(ErrorCode code) =>
        new(new Error(code), new DeliveryResult<string, string>());

    private List<Message<string, string>> Sent() =>
        _kafka.ReceivedCalls()
            .Where(c => c.GetMethodInfo().Name == nameof(IProducer<string, string>.ProduceAsync))
            .Select(c => (Message<string, string>)c.GetArguments()[1]!)
            .ToList();

    [Fact]
    public void sends_each_message_keyed_by_loan_in_order_and_marks_it_published()
    {
        var x1 = FakeOutbox.Message(_x, "loan.LoanOriginated.v1");
        var y1 = FakeOutbox.Message(_y, "loan.LoanOriginated.v1");
        var x2 = FakeOutbox.Message(_x, "loan.LoanActivated.v1");
        _outbox.Pending.AddRange([x1, y1, x2]);

        var published = _relay.Poll();

        published.Should().Be(3);
        _outbox.Published.Should().Equal(x1.Id, y1.Id, x2.Id);
        _kafka.Received(3).ProduceAsync("loan.events.v1", Arg.Any<Message<string, string>>(), Arg.Any<CancellationToken>());
        var sent = Sent();
        sent.Select(m => m.Key).Should().Equal(_x.ToString(), _y.ToString(), _x.ToString());
        sent[2].Value.Should().Contain(x2.Id.ToString()).And.Contain("loan.LoanActivated.v1");
        _outbox.Failures.Should().BeEmpty();
    }

    [Fact]
    public void an_empty_outbox_sends_nothing()
    {
        _relay.Poll().Should().Be(0);
        _kafka.DidNotReceiveWithAnyArgs().ProduceAsync(Arg.Any<string>(), Arg.Any<Message<string, string>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void a_failed_send_is_counted_and_holds_back_the_later_events_of_that_loan_only()
    {
        var x1 = FakeOutbox.Message(_x, "loan.LoanOriginated.v1");
        var y1 = FakeOutbox.Message(_y, "loan.LoanOriginated.v1");
        var x2 = FakeOutbox.Message(_x, "loan.LoanActivated.v1");
        _outbox.Pending.AddRange([x1, y1, x2]);
        // RecordTooLarge
        _kafka.ProduceAsync(
                "loan.events.v1", Arg.Is<Message<string, string>>(m => m.Key == _x.ToString()), Arg.Any<CancellationToken>())
            .Returns(_ => Failed(Produce(ErrorCode.MsgSizeTooLarge)));

        var published = _relay.Poll();

        published.Should().Be(1);
        _outbox.Published.Should().Equal(y1.Id);
        _outbox.Failures.Should().ContainSingle().Which.Should().Be(new KeyValuePair<Guid, int>(x1.Id, 1));
        // x2 was never attempted: sending it would overtake x1.
        _kafka.Received(2).ProduceAsync("loan.events.v1", Arg.Any<Message<string, string>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void a_retriable_broker_error_ends_the_batch_so_an_outage_does_not_hold_the_transaction_open()
    {
        var x1 = FakeOutbox.Message(_x, "loan.LoanOriginated.v1");
        var y1 = FakeOutbox.Message(_y, "loan.LoanOriginated.v1");
        _outbox.Pending.AddRange([x1, y1]);
        _kafka.ProduceAsync(Arg.Any<string>(), Arg.Any<Message<string, string>>(), Arg.Any<CancellationToken>())
            .Returns(_ => Failed(Produce(ErrorCode.NetworkException)));

        var published = _relay.Poll();

        published.Should().Be(0);
        _outbox.Published.Should().BeEmpty();
        _outbox.Failures.Keys.Should().Equal(x1.Id);
        _kafka.Received(1).ProduceAsync(Arg.Any<string>(), Arg.Any<Message<string, string>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void a_send_that_times_out_also_ends_the_batch()
    {
        _outbox.Pending.AddRange([FakeOutbox.Message(_x, "loan.LoanOriginated.v1"), FakeOutbox.Message(_y, "loan.LoanOriginated.v1")]);
        _kafka.ProduceAsync(Arg.Any<string>(), Arg.Any<Message<string, string>>(), Arg.Any<CancellationToken>())
            .Returns(_ => Failed(new TimeoutException("no ack")));

        _relay.Poll().Should().Be(0);
        _kafka.Received(1).ProduceAsync(Arg.Any<string>(), Arg.Any<Message<string, string>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void a_message_that_cannot_be_serialized_is_counted_and_skipped()
    {
        var broken = new IOutbox.Message(
            Guid.NewGuid(), "Loan", _x, "loan.LoanOriginated.v1", "{not json", DateTimeOffset.UtcNow);
        var y1 = FakeOutbox.Message(_y, "loan.LoanOriginated.v1");
        _outbox.Pending.AddRange([broken, y1]);

        _relay.Poll().Should().Be(1);

        _outbox.Failures.Keys.Should().Equal(broken.Id);
        _outbox.Published.Should().Equal(y1.Id);
    }

    [Fact]
    public void a_database_failure_after_the_send_propagates_so_the_transaction_rolls_back()
    {
        _outbox.Pending.Add(FakeOutbox.Message(_x, "loan.LoanOriginated.v1"));
        _outbox.MarkPublishedFails = new InvalidOperationException("connection lost");

        var act = _relay.Poll;

        act.Should().Throw<InvalidOperationException>().WithMessage("connection lost");
        // The send happened and will happen again on the next poll: at-least-once.
        _kafka.Received(1).ProduceAsync(Arg.Any<string>(), Arg.Any<Message<string, string>>(), Arg.Any<CancellationToken>());
        _outbox.Failures.Should().BeEmpty();
    }

    [Fact]
    public void the_scheduled_entry_point_swallows_failures_so_the_scheduler_keeps_running()
    {
        _outbox.Pending.Add(FakeOutbox.Message(_x, "loan.LoanOriginated.v1"));
        _outbox.MarkPublishedFails = new InvalidOperationException("connection lost");

        var act = _relay.ScheduledPoll;

        act.Should().NotThrow();
    }
}
