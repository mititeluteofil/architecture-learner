using Confluent.Kafka;
using FluentAssertions;
using LoanServicing.PaymentsService.Application.Error;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace LoanServicing.PaymentsService.Adapter.Messaging.Tests;

/// <summary>ADR-0024: exponential backoff from 1 s, capped at 30 s, four retries, then <c>&lt;topic&gt;.dlt</c>.</summary>
public class KafkaConsumerConfigurationTest
{
    private readonly IProducer<string, string> _kafka = Substitute.For<IProducer<string, string>>();
    private readonly List<TimeSpan> _sleeps = [];
    private readonly KafkaConsumerErrorHandler _handler;

    public KafkaConsumerConfigurationTest()
    {
        _kafka.ProduceAsync(Arg.Any<TopicPartition>(), Arg.Any<Message<string, string>>(), Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromResult(new DeliveryResult<string, string>()));
        _handler = new KafkaConsumerErrorHandler(
            _kafka, NullLogger<KafkaConsumerErrorHandler>.Instance, (delay, _) => _sleeps.Add(delay));
    }

    private static ConsumeResult<string, string> Record() => new()
    {
        Topic = "loan.replies.v1",
        Partition = 4,
        Offset = 9,
        Message = new Message<string, string> { Key = "k", Value = "v" },
    };

    /// <summary>Runs a record that always fails with <paramref name="failure"/>; returns the attempts and the dead-letter send.</summary>
    private (int Attempts, (TopicPartition Target, Message<string, string> Message)? DeadLetter) Run(Exception failure)
    {
        var attempts = 0;
        _handler.Handle(Record(), _ =>
        {
            attempts++;
            throw failure;
        }, CancellationToken.None);
        var sent = _kafka.ReceivedCalls()
            .Where(c => c.GetMethodInfo().Name == nameof(IProducer<string, string>.ProduceAsync))
            .Select(c => ((TopicPartition)c.GetArguments()[0]!, (Message<string, string>)c.GetArguments()[1]!))
            .Cast<(TopicPartition, Message<string, string>)?>()
            .SingleOrDefault();
        return (attempts, sent);
    }

    [Fact]
    public void the_backoff_settings_are_those_of_the_adr()
    {
        var (attempts, _) = Run(new InvalidOperationException("database is down"));

        attempts.Should().Be(5);
        _sleeps.Should().Equal(
            TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(9), TimeSpan.FromSeconds(27));
        KafkaConsumerErrorHandler.MaxInterval.Should().Be(TimeSpan.FromSeconds(30));
    }

    [Fact]
    public void every_consumed_topic_has_a_dead_letter_topic_named_after_it()
    {
        KafkaConsumerErrorHandler.DeadLetterTopic(KafkaTopics.LoanReplies).Should().Be("loan.replies.v1.dlt");
        KafkaConsumerErrorHandler.DeadLetterTopic(KafkaTopics.LoanEvents).Should().Be("loan.events.v1.dlt");
    }

    public static TheoryData<Exception> Fatal => new()
    {
        new MalformedMessageException("bad"),
        new ArgumentException("bad"),
    };

    [Theory]
    [MemberData(nameof(Fatal))]
    public void a_malformed_message_or_illegal_argument_is_dead_lettered_at_once_on_the_same_partition(Exception fatal)
    {
        var (attempts, deadLetter) = Run(fatal);

        attempts.Should().Be(1);
        _sleeps.Should().BeEmpty();
        deadLetter.Should().NotBeNull();
        deadLetter!.Value.Target.Topic.Should().Be("loan.replies.v1.dlt");
        deadLetter.Value.Target.Partition.Value.Should().Be(4);
        deadLetter.Value.Message.Key.Should().Be("k");
        deadLetter.Value.Message.Value.Should().Be("v");
    }

    public static TheoryData<Exception> Retryable => new()
    {
        new InvalidOperationException("database is down"),
        new ConcurrentModification(Guid.NewGuid()),
    };

    [Theory]
    [MemberData(nameof(Retryable))]
    public void anything_else_is_retried_first(Exception failure)
    {
        var (attempts, deadLetter) = Run(failure);

        attempts.Should().Be(5);
        deadLetter.Should().NotBeNull();
        deadLetter!.Value.Target.Partition.Value.Should().Be(4);
    }

    [Fact]
    public void a_record_that_succeeds_on_a_retry_is_not_dead_lettered()
    {
        var attempts = 0;
        _handler.Handle(Record(), _ =>
        {
            if (++attempts < 3)
            {
                throw new InvalidOperationException("transient");
            }
        }, CancellationToken.None);

        attempts.Should().Be(3);
        _kafka.ReceivedCalls().Should().BeEmpty();
    }
}
