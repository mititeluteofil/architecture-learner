using Confluent.Kafka;
using NSubstitute;

namespace LoanServicing.Payments.Adapter.Messaging.Tests;

/// <summary>A Kafka producer that only records what the real relay sends; contract tests read the records back.</summary>
internal sealed class RecordingProducer
{
    public List<(string Topic, Message<string, string> Message)> Sent { get; } = [];

    public IProducer<string, string> Producer { get; } = Substitute.For<IProducer<string, string>>();

    public RecordingProducer() =>
        Producer.ProduceAsync(Arg.Any<string>(), Arg.Any<Message<string, string>>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                var topic = call.ArgAt<string>(0);
                var message = call.ArgAt<Message<string, string>>(1);
                Sent.Add((topic, message));
                return Task.FromResult(new DeliveryResult<string, string>
                {
                    Topic = topic,
                    Message = message,
                    Status = PersistenceStatus.Persisted,
                });
            });
}
