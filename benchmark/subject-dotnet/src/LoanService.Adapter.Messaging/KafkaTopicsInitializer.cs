using Confluent.Kafka;
using Confluent.Kafka.Admin;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace LoanServicing.LoanService.Adapter.Messaging;

/// <summary>
/// Creates <c>loan.events.v1</c> with 6 partitions and the broker's default replication at startup, as Spring's
/// <c>KafkaAdmin</c> does for a <c>NewTopic</c> bean: an existing topic is fine, other failures are only logged.
/// </summary>
public sealed class KafkaTopicsInitializer(IConfiguration configuration, ILogger<KafkaTopicsInitializer> log) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var admin = new AdminClientBuilder(new AdminClientConfig
            {
                BootstrapServers = MessagingServiceCollectionExtensions.BootstrapServers(configuration),
            }).Build();
            await admin.CreateTopicsAsync(
                [new TopicSpecification { Name = KafkaTopics.LoanEvents, NumPartitions = KafkaTopics.Partitions, ReplicationFactor = -1 }],
                new CreateTopicsOptions { RequestTimeout = TimeSpan.FromSeconds(30) });
        }
        catch (CreateTopicsException e) when (e.Results.All(r => r.Error.Code == ErrorCode.TopicAlreadyExists))
        {
        }
        catch (Exception e)
        {
            log.LogError("Could not create topic {Topic}: {Error}", KafkaTopics.LoanEvents, e.Message);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
