using System.Buffers.Binary;
using System.Text;
using Confluent.Kafka;
using Microsoft.Extensions.Logging;

namespace LoanServicing.LoanAdapterMessaging;

/// <summary>
/// ADR-0024: exponential backoff (1 s up to 30 s, 5 attempts), then the record goes to <c>&lt;topic&gt;.dlt</c>.
/// <c>ConcurrentModification</c> and transient database errors are retried; a <see cref="MalformedCommand"/> is not.
/// A refused payment never gets here: it becomes a rejection reply. This is the stand-in for Spring's
/// <c>DefaultErrorHandler</c> with a <c>DeadLetterPublishingRecoverer</c>: the retries happen in-process, on the
/// consumer's thread, before the offset is committed.
/// </summary>
internal sealed class CommandErrorHandling
{
    private static readonly TimeSpan SendTimeout = TimeSpan.FromSeconds(15);

    private readonly IProducer<string, string> _producer;
    private readonly TimeSpan _initialInterval;
    private readonly TimeSpan _maxInterval;
    private readonly int _attempts;
    private readonly ILogger _log;

    internal CommandErrorHandling(IProducer<string, string> producer, TimeSpan initialInterval, TimeSpan maxInterval, int attempts, ILogger log)
    {
        _producer = producer;
        _initialInterval = initialInterval;
        _maxInterval = maxInterval;
        _attempts = attempts;
        _log = log;
    }

    /// <summary>
    /// Runs <paramref name="handler"/> on the record; on failure retries it (<c>attempts - 1</c> times) and then
    /// dead-letters the record. Returns once the record is handled or dead-lettered, so the caller may commit it.
    /// </summary>
    internal async Task Handle(ConsumeResult<string, string> record, string groupId, Action<string> handler, CancellationToken stoppingToken)
    {
        TimeSpan delay = _initialInterval;
        int attempt = 1;
        while (true)
        {
            try
            {
                handler(record.Message.Value);
                return;
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                if (e is MalformedCommand || attempt >= _attempts)
                {
                    _log.LogError(e, "Giving up on {Topic}[{Partition}]@{Offset} after {Attempt} attempt(s); dead-lettering it",
                        record.Topic, record.Partition.Value, record.Offset.Value, attempt);
                    DeadLetter(record, groupId, e);
                    return;
                }

                _log.LogWarning(e, "Handling {Topic}[{Partition}]@{Offset} failed (attempt {Attempt} of {Max}); retrying in {Delay}",
                    record.Topic, record.Partition.Value, record.Offset.Value, attempt, _attempts, delay);
                await Task.Delay(delay, stoppingToken);
                delay = TimeSpan.FromTicks(Math.Min(delay.Ticks * 2, _maxInterval.Ticks));
                attempt++;
            }
        }
    }

    /// <summary>Publishes the record unchanged to <c>&lt;topic&gt;.dlt</c>, with the <c>kafka_dlt-*</c> headers of Spring.</summary>
    private void DeadLetter(ConsumeResult<string, string> record, string groupId, Exception failure)
    {
        Exception cause = failure.InnerException ?? failure;
        var headers = new Headers
        {
            { "kafka_dlt-original-topic", Utf8(record.Topic) },
            { "kafka_dlt-original-partition", BigEndian(record.Partition.Value) },
            { "kafka_dlt-original-offset", BigEndian(record.Offset.Value) },
            { "kafka_dlt-original-timestamp", BigEndian(record.Message.Timestamp.UnixTimestampMs) },
            { "kafka_dlt-original-timestamp-type", Utf8(record.Message.Timestamp.Type.ToString()) },
            { "kafka_dlt-original-consumer-group", Utf8(groupId) },
            { "kafka_dlt-exception-fqcn", Utf8(failure.GetType().FullName ?? failure.GetType().Name) },
            { "kafka_dlt-exception-cause-fqcn", Utf8(cause.GetType().FullName ?? cause.GetType().Name) },
            { "kafka_dlt-exception-message", Utf8(failure.Message) },
            { "kafka_dlt-exception-stacktrace", Utf8(failure.ToString()) },
        };
        _producer.ProduceAsync(record.Topic + KafkaTopics.DeadLetterSuffix,
                new Message<string, string> { Key = record.Message.Key, Value = record.Message.Value, Headers = headers })
            .WaitAsync(SendTimeout)
            .GetAwaiter()
            .GetResult();
    }

    private static byte[] Utf8(string text) => Encoding.UTF8.GetBytes(text);

    private static byte[] BigEndian(int value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(bytes, value);
        return bytes;
    }

    private static byte[] BigEndian(long value)
    {
        var bytes = new byte[8];
        BinaryPrimitives.WriteInt64BigEndian(bytes, value);
        return bytes;
    }
}
