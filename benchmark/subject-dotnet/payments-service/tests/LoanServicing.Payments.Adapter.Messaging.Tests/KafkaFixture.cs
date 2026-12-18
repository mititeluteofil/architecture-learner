using Confluent.Kafka;
using Confluent.Kafka.Admin;
using Testcontainers.Kafka;

namespace LoanServicing.Payments.Adapter.Messaging.Tests;

[CollectionDefinition(Name)]
public sealed class KafkaCollection : ICollectionFixture<KafkaFixture>
{
    public const string Name = "kafka";
}

/// <summary>One Kafka 3.8 broker per run, with the real topics created the way the app creates them.</summary>
public sealed class KafkaFixture : IAsyncLifetime
{
    private readonly KafkaContainer _kafka = new KafkaBuilder("apache/kafka:3.8.0").Build();

    public string BootstrapServers => _kafka.GetBootstrapAddress();

    public async Task InitializeAsync()
    {
        await _kafka.StartAsync();
        using var admin = new AdminClientBuilder(new AdminClientConfig { BootstrapServers = BootstrapServers }).Build();
        await admin.CreateTopicsAsync(KafkaTopics.All());
    }

    public Task DisposeAsync() => _kafka.DisposeAsync().AsTask();

    public IProducer<string, string> Producer() => KafkaProducers.Create(BootstrapServers);

    /// <summary>Reads the topic from the start until <paramref name="expected"/> records with the key arrive (or time runs out).</summary>
    public List<ConsumeResult<string, string>> Read(string topic, string key, int expected, TimeSpan timeout)
    {
        var found = new List<ConsumeResult<string, string>>();
        using var consumer = new ConsumerBuilder<string, string>(new ConsumerConfig
        {
            BootstrapServers = BootstrapServers,
            GroupId = "read-" + Guid.NewGuid(),
            AutoOffsetReset = AutoOffsetReset.Earliest,
        }).Build();
        consumer.Subscribe(topic);
        var deadline = DateTime.UtcNow + timeout;
        while (found.Count < expected && DateTime.UtcNow < deadline)
        {
            var result = consumer.Consume(TimeSpan.FromMilliseconds(500));
            if (result is not null && key == result.Message.Key)
            {
                found.Add(result);
            }
        }

        return found;
    }
}
