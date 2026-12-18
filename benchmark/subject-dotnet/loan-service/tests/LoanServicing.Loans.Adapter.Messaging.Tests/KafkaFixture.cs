using Confluent.Kafka;
using Confluent.Kafka.Admin;
using Testcontainers.Kafka;

namespace LoanServicing.Loans.Adapter.Messaging.Tests;

[CollectionDefinition(Name)]
public sealed class KafkaCollection : ICollectionFixture<KafkaFixture>
{
    public const string Name = "kafka";
}

/// <summary>One Kafka 3.8 broker per run, with the real topic (6 partitions) created the way the app creates it.</summary>
public sealed class KafkaFixture : IAsyncLifetime
{
    private readonly KafkaContainer _kafka = new KafkaBuilder("apache/kafka:3.8.0").Build();

    public string BootstrapServers => _kafka.GetBootstrapAddress();

    public async Task InitializeAsync()
    {
        await _kafka.StartAsync();
        using var admin = new AdminClientBuilder(new AdminClientConfig { BootstrapServers = BootstrapServers }).Build();
        await admin.CreateTopicsAsync([KafkaTopics.LoanEvents()]);
    }

    public Task DisposeAsync() => _kafka.DisposeAsync().AsTask();

    public IProducer<string, string> Producer() => KafkaProducers.Create(BootstrapServers);

    /// <summary>Reads the topic from the start until <paramref name="expected"/> records with one of the keys arrive (or time runs out).</summary>
    public List<ConsumeResult<string, string>> Read(ISet<string> keys, int expected, TimeSpan timeout) =>
        KafkaReader.Read(BootstrapServers, keys, expected, timeout);
}

public static class KafkaReader
{
    public static List<ConsumeResult<string, string>> Read(string bootstrapServers, ISet<string> keys, int expected,
        TimeSpan timeout)
    {
        var found = new List<ConsumeResult<string, string>>();
        using var consumer = new ConsumerBuilder<string, string>(new ConsumerConfig
        {
            BootstrapServers = bootstrapServers,
            GroupId = "test-" + Guid.NewGuid(),
            AutoOffsetReset = AutoOffsetReset.Earliest,
        }).Build();
        consumer.Subscribe(KafkaTopics.LoanEventsName);
        var deadline = DateTime.UtcNow + timeout;
        while (found.Count < expected && DateTime.UtcNow < deadline)
        {
            Collect(consumer, keys, found, TimeSpan.FromMilliseconds(500));
        }

        // A short extra poll so unexpected extra records (duplicates) are not missed.
        Collect(consumer, keys, found, TimeSpan.FromMilliseconds(500));
        return found;
    }

    private static void Collect(IConsumer<string, string> consumer, ISet<string> keys,
        List<ConsumeResult<string, string>> found, TimeSpan wait)
    {
        var end = DateTime.UtcNow + wait;
        while (DateTime.UtcNow < end)
        {
            var result = consumer.Consume(TimeSpan.FromMilliseconds(100));
            if (result is not null && keys.Contains(result.Message.Key))
            {
                found.Add(result);
            }
        }
    }
}
