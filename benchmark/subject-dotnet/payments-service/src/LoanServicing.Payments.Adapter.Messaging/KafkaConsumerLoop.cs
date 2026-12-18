using System.Text;
using Confluent.Kafka;
using Microsoft.Extensions.Logging;

namespace LoanServicing.Payments.Adapter.Messaging;

/// <summary>
/// The hand-written counterpart of Spring's <c>@KafkaListener</c> with <c>DefaultErrorHandler</c> and a
/// dead-letter recoverer (ADR-0024). One thread polls; a failed message is retried in process after the
/// <see cref="KafkaErrorHandling.BackOffIntervals"/> waits, and when the retries run out (or at once for a
/// <see cref="MalformedMessageException"/>) it is produced to <c>&lt;topic&gt;.dlt</c> with the same key and value.
/// The offset is committed only after the message was handled or dead-lettered.
/// </summary>
public sealed class KafkaConsumerLoop(string bootstrapServers, string groupId, string topic,
    Action<ConsumeResult<string, string>> handler, ILogger log, IReadOnlyList<TimeSpan>? backOff = null)
{
    private static readonly TimeSpan PollTimeout = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan DeadLetterRetry = TimeSpan.FromSeconds(1);

    private readonly IReadOnlyList<TimeSpan> _backOff = backOff ?? KafkaErrorHandling.BackOffIntervals();

    /// <summary>Blocks until <paramref name="stoppingToken"/> is cancelled.</summary>
    public void Run(CancellationToken stoppingToken)
    {
        using var consumer = new ConsumerBuilder<string, string>(new ConsumerConfig
        {
            BootstrapServers = bootstrapServers,
            GroupId = groupId,
            AutoOffsetReset = AutoOffsetReset.Earliest,
            EnableAutoCommit = false,
        }).Build();
        using var deadLetters = KafkaProducers.Create(bootstrapServers);
        consumer.Subscribe(topic);
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                ConsumeResult<string, string>? record;
                try
                {
                    record = consumer.Consume(PollTimeout);
                }
                catch (ConsumeException e)
                {
                    log.LogWarning("Consuming {Topic} failed: {Error}", topic, e.Error.Reason);
                    continue;
                }

                if (record is null || record.IsPartitionEOF)
                {
                    continue;
                }

                if (!Process(record, deadLetters, stoppingToken))
                {
                    return;
                }

                consumer.Commit(record);
            }
        }
        catch (OperationCanceledException)
        {
            // Shutting down; the uncommitted message is delivered again next start.
        }
        finally
        {
            consumer.Close();
        }
    }

    /// <summary>False when cancelled before the message was handled or dead-lettered (so it must not be committed).</summary>
    private bool Process(ConsumeResult<string, string> record, IProducer<string, string> deadLetters,
        CancellationToken stoppingToken)
    {
        var retry = 0;
        while (true)
        {
            try
            {
                handler(record);
                return true;
            }
            catch (Exception e)
            {
                if (!KafkaErrorHandling.IsRetryable(e) || retry >= _backOff.Count)
                {
                    log.LogError("Giving up on {Topic}[{Partition}]@{Offset}, sending it to the dead-letter topic: {Error}",
                        record.Topic, record.Partition.Value, record.Offset.Value, e.Message);
                    return DeadLetter(record, e, deadLetters, stoppingToken);
                }

                var wait = _backOff[retry++];
                log.LogWarning("Handling {Topic}[{Partition}]@{Offset} failed, retry {Retry} in {Wait}: {Error}",
                    record.Topic, record.Partition.Value, record.Offset.Value, retry, wait, e.Message);
                if (stoppingToken.WaitHandle.WaitOne(wait))
                {
                    return false;
                }
            }
        }
    }

    private bool DeadLetter(ConsumeResult<string, string> record, Exception error, IProducer<string, string> producer,
        CancellationToken stoppingToken)
    {
        var message = new Message<string, string>
        {
            Key = record.Message.Key,
            Value = record.Message.Value,
            Headers = new Headers(),
        };
        foreach (var header in record.Message.Headers ?? new Headers())
        {
            message.Headers.Add(header.Key, header.GetValueBytes());
        }

        Add(message, "kafka_dlt-original-topic", record.Topic);
        Add(message, "kafka_dlt-original-partition", record.Partition.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Add(message, "kafka_dlt-original-offset", record.Offset.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Add(message, "kafka_dlt-exception-fqcn", error.GetType().FullName ?? error.GetType().Name);
        Add(message, "kafka_dlt-exception-message", error.Message);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                producer.ProduceAsync(KafkaTopics.DeadLetter(record.Topic), message, stoppingToken)
                    .GetAwaiter().GetResult();
                return true;
            }
            catch (OperationCanceledException)
            {
                return false;
            }
            catch (Exception e)
            {
                log.LogWarning("Could not publish to the dead-letter topic, trying again: {Error}", e.Message);
                if (stoppingToken.WaitHandle.WaitOne(DeadLetterRetry))
                {
                    return false;
                }
            }
        }

        return false;
    }

    private static void Add(Message<string, string> message, string key, string value) =>
        message.Headers.Add(key, Encoding.UTF8.GetBytes(value));
}
