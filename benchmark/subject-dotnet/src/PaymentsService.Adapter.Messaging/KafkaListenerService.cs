using Confluent.Kafka;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace LoanServicing.PaymentsService.Adapter.Messaging;

/// <summary>
/// Stands in for Spring's <c>@KafkaListener</c>: consumes one topic in group <c>Payments:Kafka:Group</c>
/// (default <c>payments-service</c>), one record at a time, committed after it was handled or dead-lettered.
/// </summary>
internal sealed class KafkaListenerService(
    string topic,
    Action<string> handler,
    IConfiguration configuration,
    KafkaConsumerErrorHandler errorHandler,
    ILogger<KafkaListenerService> log) : BackgroundService
{
    internal const string DefaultGroup = "payments-service";

    protected override Task ExecuteAsync(CancellationToken stoppingToken) => Task.Run(() => Run(stoppingToken), CancellationToken.None);

    private void Run(CancellationToken stoppingToken)
    {
        using var consumer = new ConsumerBuilder<string, string>(new ConsumerConfig
        {
            BootstrapServers = MessagingServiceCollectionExtensions.BootstrapServers(configuration),
            GroupId = configuration["Payments:Kafka:Group"] is { Length: > 0 } group ? group : DefaultGroup,
            AutoOffsetReset = AutoOffsetReset.Earliest,
            EnableAutoCommit = false,
        }).Build();
        consumer.Subscribe(topic);
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                ConsumeResult<string, string>? record;
                try
                {
                    record = consumer.Consume(stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (ConsumeException e)
                {
                    log.LogWarning("Kafka consume of {Topic} failed: {Error}", topic, e.Error.Reason);
                    continue;
                }

                if (record is null || record.IsPartitionEOF)
                {
                    continue;
                }

                try
                {
                    errorHandler.Handle(record, r => handler(r.Message.Value ?? ""), stoppingToken);
                    consumer.Commit(record);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception e)
                {
                    // Could not even dead-letter it: go back to the record and try again.
                    log.LogError("Record {Topic}@{Offset} could not be handled or dead-lettered: {Error}", topic, record.Offset.Value, e.ToString());
                    consumer.Seek(record.TopicPartitionOffset);
                    stoppingToken.WaitHandle.WaitOne(TimeSpan.FromSeconds(1));
                }
            }
        }
        finally
        {
            consumer.Close();
        }
    }
}
