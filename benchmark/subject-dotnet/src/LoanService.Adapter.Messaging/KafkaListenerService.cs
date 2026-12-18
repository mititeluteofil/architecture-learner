using Confluent.Kafka;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace LoanServicing.LoanService.Adapter.Messaging;

/// <summary>
/// Stands in for Spring's <c>@KafkaListener</c> on <c>loan.commands.v1</c>: group <c>Loan:Kafka:Commands:Group</c>
/// (default <c>loan-service</c>), one record at a time, committed after it was handled or dead-lettered.
/// </summary>
internal sealed class KafkaListenerService(
    IConfiguration configuration,
    ApplyPaymentCommandListener listener,
    KafkaConsumerErrorHandler errorHandler,
    ILogger<KafkaListenerService> log) : BackgroundService
{
    internal const string DefaultGroup = "loan-service";

    protected override Task ExecuteAsync(CancellationToken stoppingToken) => Task.Run(() => Run(stoppingToken), CancellationToken.None);

    private void Run(CancellationToken stoppingToken)
    {
        using var consumer = new ConsumerBuilder<string, string>(new ConsumerConfig
        {
            BootstrapServers = MessagingServiceCollectionExtensions.BootstrapServers(configuration),
            GroupId = configuration["Loan:Kafka:Commands:Group"] is { Length: > 0 } group ? group : DefaultGroup,
            AutoOffsetReset = AutoOffsetReset.Earliest,
            EnableAutoCommit = false,
        }).Build();
        consumer.Subscribe(KafkaTopics.LoanCommands);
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
                    log.LogWarning("Kafka consume failed: {Error}", e.Error.Reason);
                    continue;
                }

                if (record is null || record.IsPartitionEOF)
                {
                    continue;
                }

                try
                {
                    errorHandler.Handle(record, r => listener.OnMessage(r.Message.Value ?? ""), stoppingToken);
                    consumer.Commit(record);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception e)
                {
                    // Could not even dead-letter it: go back to the record and try again.
                    log.LogError("Record {Offset} could not be handled or dead-lettered: {Error}", record.Offset.Value, e.ToString());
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
