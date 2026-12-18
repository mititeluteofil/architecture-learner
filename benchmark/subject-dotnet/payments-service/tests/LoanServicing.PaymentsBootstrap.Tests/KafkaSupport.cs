using System.Text.Json.Nodes;
using Confluent.Kafka;
using Confluent.Kafka.Admin;
using Testcontainers.Kafka;

namespace LoanServicing.PaymentsBootstrap.Tests;

/// <summary>One Kafka 3.8 broker for the whole test run, plus a tiny consumer for reading what the relay sent.</summary>
internal static class KafkaSupport
{
    internal const string Topic = "loan.events.v1";

    private static readonly Lazy<string> Started = new(Start, LazyThreadSafetyMode.ExecutionAndPublication);

    internal static string BootstrapServers => Started.Value;

    internal static void CreateTopic(int partitions)
    {
        using IAdminClient admin = new AdminClientBuilder(new AdminClientConfig { BootstrapServers = BootstrapServers }).Build();
        try
        {
            admin.CreateTopicsAsync([new TopicSpecification { Name = Topic, NumPartitions = partitions, ReplicationFactor = 1 }]).GetAwaiter().GetResult();
        }
        catch (CreateTopicsException e) when (e.Results.All(r => r.Error.Code == ErrorCode.TopicAlreadyExists))
        {
            // Already there.
        }
    }

    internal static int PartitionCount()
    {
        using IAdminClient admin = new AdminClientBuilder(new AdminClientConfig { BootstrapServers = BootstrapServers }).Build();
        return admin.GetMetadata(Topic, TimeSpan.FromSeconds(10)).Topics.Single().Partitions.Count;
    }

    /// <summary>Reads <c>loan.events.v1</c> from the start until <paramref name="done"/> accepts what was read, or the time is up.</summary>
    internal static List<ConsumeResult<string, string>> Consume(Func<List<ConsumeResult<string, string>>, bool> done, TimeSpan timeout) =>
        Consume(Topic, done, timeout);

    /// <summary>Reads <paramref name="topic"/> from the start until <paramref name="done"/> accepts what was read, or the time is up.</summary>
    internal static List<ConsumeResult<string, string>> Consume(string topic, Func<List<ConsumeResult<string, string>>, bool> done, TimeSpan timeout)
    {
        var records = new List<ConsumeResult<string, string>>();
        var config = new ConsumerConfig
        {
            BootstrapServers = BootstrapServers,
            GroupId = "test-" + Guid.NewGuid(),
            AutoOffsetReset = AutoOffsetReset.Earliest,
            EnableAutoCommit = false,
        };
        using IConsumer<string, string> consumer = new ConsumerBuilder<string, string>(config).Build();
        consumer.Subscribe(topic);
        DateTime deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline && !done(records))
        {
            ConsumeResult<string, string>? result;
            try
            {
                result = consumer.Consume(TimeSpan.FromMilliseconds(300));
            }
            catch (ConsumeException e) when (e.Error.Code == ErrorCode.UnknownTopicOrPart)
            {
                // The relay creates the topic in the background after the service starts. Keep polling until it
                // exists, as Java's KafkaConsumer does, instead of failing.
                continue;
            }

            if (result is not null)
            {
                records.Add(result);
            }
        }

        return records;
    }

    /// <summary>Sends one record and waits for the broker's ack.</summary>
    internal static void Send(string topic, string key, string value)
    {
        var config = new ProducerConfig { BootstrapServers = BootstrapServers };
        using IProducer<string, string> producer = new ProducerBuilder<string, string>(config).Build();
        producer.ProduceAsync(topic, new Message<string, string> { Key = key, Value = value }).GetAwaiter().GetResult();
    }

    internal static JsonNode Envelope(ConsumeResult<string, string> record) => JsonNode.Parse(record.Message.Value)!;

    private static string Start()
    {
        var container = new KafkaBuilder("apache/kafka:3.8.0").Build();
        container.StartAsync().GetAwaiter().GetResult();
        // GetBootstrapAddress() is "PLAINTEXT://host:port".
        return new Uri(container.GetBootstrapAddress()).Authority;
    }
}
