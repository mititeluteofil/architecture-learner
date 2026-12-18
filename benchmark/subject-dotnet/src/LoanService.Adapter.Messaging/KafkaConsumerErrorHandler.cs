using Confluent.Kafka;
using LoanServicing.LoanService.Domain.Error;
using Microsoft.Extensions.Logging;

namespace LoanServicing.LoanService.Adapter.Messaging;

/// <summary>
/// ADR-0024: a failing record is retried with exponential backoff (1 s, 3 s, 9 s, 27 s: five attempts in all),
/// then published to <c>&lt;topic&gt;.dlt</c> on the same partition and skipped. A malformed message and an illegal
/// argument cannot succeed later, so they skip the retries. Stands in for Spring's <c>DefaultErrorHandler</c>
/// with a <c>DeadLetterPublishingRecoverer</c>; unlike it, the dead-letter record carries no <c>kafka_dlt-*</c> headers.
/// </summary>
public sealed class KafkaConsumerErrorHandler(
    IProducer<string, string> kafka,
    ILogger<KafkaConsumerErrorHandler> log,
    Action<TimeSpan, CancellationToken>? sleep = null)
{
    internal static readonly TimeSpan[] Backoff =
        [TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(9), TimeSpan.FromSeconds(27)];

    internal static readonly TimeSpan MaxInterval = TimeSpan.FromSeconds(30);
    internal static readonly TimeSpan SendTimeout = TimeSpan.FromSeconds(30);

    private readonly Action<TimeSpan, CancellationToken> _sleep = sleep ?? WaitFor;

    internal static string DeadLetterTopic(string topic) => topic + KafkaTopics.DeadLetterSuffix;

    /// <summary>Everything is retried except what can never succeed: ConcurrentModification and database errors stay retryable.</summary>
    internal static bool IsRetryable(Exception error) =>
        error is not (MalformedMessageException or ArgumentException or DomainException);

    /// <summary>
    /// Runs <paramref name="process"/> for the record, retrying and dead-lettering as described above. Returns when the
    /// record is done (processed or dead-lettered); throws if it could not be dead-lettered or on cancellation.
    /// </summary>
    public void Handle(ConsumeResult<string, string> record, Action<ConsumeResult<string, string>> process, CancellationToken cancellationToken)
    {
        var retries = 0;
        while (true)
        {
            try
            {
                process(record);
                return;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception e)
            {
                if (!IsRetryable(e) || retries >= Backoff.Length)
                {
                    log.LogError(
                        "Record {Topic}[{Partition}]@{Offset} failed ({Error}); sending it to the dead-letter topic",
                        record.Topic, record.Partition.Value, record.Offset.Value, e.ToString());
                    DeadLetter(record);
                    return;
                }

                var delay = Backoff[retries] < MaxInterval ? Backoff[retries] : MaxInterval;
                retries++;
                log.LogWarning(
                    "Record {Topic}[{Partition}]@{Offset} failed ({Error}); retry {Retry} in {Delay}",
                    record.Topic, record.Partition.Value, record.Offset.Value, e.Message, retries, delay);
                _sleep(delay, cancellationToken);
            }
        }
    }

    private void DeadLetter(ConsumeResult<string, string> record)
    {
        var target = new TopicPartition(DeadLetterTopic(record.Topic), record.Partition);
        kafka.ProduceAsync(
                target,
                new Message<string, string>
                {
                    Key = record.Message.Key,
                    Value = record.Message.Value,
                    Headers = record.Message.Headers,
                })
            .WaitAsync(SendTimeout)
            .GetAwaiter()
            .GetResult();
    }

    private static void WaitFor(TimeSpan delay, CancellationToken cancellationToken) =>
        cancellationToken.WaitHandle.WaitOne(delay);
}
