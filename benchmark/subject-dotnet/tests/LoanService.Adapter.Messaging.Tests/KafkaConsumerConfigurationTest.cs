using Confluent.Kafka;
using FluentAssertions;
using LoanServicing.LoanService.Domain.Error;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace LoanServicing.LoanService.Adapter.Messaging.Tests;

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
        Topic = "loan.commands.v1",
        Partition = 3,
        Offset = 7,
        Message = new Message<string, string> { Key = "key", Value = "value" },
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
    public void there_are_four_retries_after_the_first_attempt_with_the_documented_intervals()
    {
        var (attempts, _) = Run(new InvalidOperationException("database is down"));

        attempts.Should().Be(5);
        _sleeps.Should().Equal(
            TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(9), TimeSpan.FromSeconds(27));
        KafkaConsumerErrorHandler.MaxInterval.Should().Be(TimeSpan.FromSeconds(30));
    }

    [Fact]
    public void the_dead_letter_topic_is_the_topic_name_plus_dlt()
    {
        KafkaConsumerErrorHandler.DeadLetterTopic(KafkaTopics.LoanCommands)
            .Should().Be("loan.commands.v1.dlt").And.Be(KafkaTopics.LoanCommandsDlt);
    }

    public static TheoryData<Exception> Fatal => new()
    {
        new MalformedMessageException("bad"),
        new ArgumentException("bad"),
        new LoanNotFound(Guid.NewGuid()),
    };

    [Theory]
    [MemberData(nameof(Fatal))]
    public void what_cannot_succeed_later_is_dead_lettered_at_once_on_the_same_partition(Exception fatal)
    {
        var (attempts, deadLetter) = Run(fatal);

        attempts.Should().Be(1);
        _sleeps.Should().BeEmpty();
        deadLetter.Should().NotBeNull();
        deadLetter!.Value.Target.Topic.Should().Be("loan.commands.v1.dlt");
        deadLetter.Value.Target.Partition.Value.Should().Be(3);
        deadLetter.Value.Message.Key.Should().Be("key");
        deadLetter.Value.Message.Value.Should().Be("value");
    }

    [Fact]
    public void anything_else_is_retried_before_it_is_dead_lettered()
    {
        var (attempts, deadLetter) = Run(new InvalidOperationException("database is down"));

        attempts.Should().Be(5);
        deadLetter.Should().NotBeNull();
        deadLetter!.Value.Target.Partition.Value.Should().Be(3);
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
