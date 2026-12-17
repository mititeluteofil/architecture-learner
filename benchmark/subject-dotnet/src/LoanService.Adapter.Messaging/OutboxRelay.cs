using Confluent.Kafka;
using Microsoft.Extensions.Logging;

namespace LoanServicing.LoanService.Adapter.Messaging;

/// <summary>
/// Moves outbox rows to Kafka (ADR-0020). One batch is one transaction: lock up to 100 unpublished rows, send each
/// with the ack awaited, mark it published, commit. Delivery is at-least-once: if the process dies after a send
/// and before the commit, the row is sent again, with the same envelope id.
/// <para>
/// Order per loan: when a send fails, the rest of that loan's rows in the batch wait for the next poll. A
/// retriable broker error ends the batch, so an outage does not keep the transaction and its locks open.
/// </para>
/// </summary>
public sealed class OutboxRelay(
    IOutbox outbox,
    IProducer<string, string> kafka,
    EventEnvelopeSerializer serializer,
    ITransactionOperations transaction,
    ILogger<OutboxRelay> log)
{
    internal const int BatchSize = 100;
    internal static readonly TimeSpan SendTimeout = TimeSpan.FromSeconds(30);

    internal void ScheduledPoll()
    {
        try
        {
            Poll();
        }
        catch (Exception e)
        {
            // Database or broker trouble; the rows are still unpublished, so the next poll retries.
            log.LogWarning("Outbox relay poll failed: {Error}", e.ToString());
        }
    }

    /// <summary>Relays one batch and returns how many messages were published.</summary>
    public int Poll() => transaction.Execute(RelayBatch);

    private int RelayBatch()
    {
        var batch = outbox.LockBatch(BatchSize);
        var held = new HashSet<Guid>();
        var published = 0;
        foreach (var message in batch)
        {
            if (held.Contains(message.AggregateId))
            {
                continue;
            }

            try
            {
                Send(message);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception e)
            {
                outbox.RecordFailure(message.Id);
                log.LogWarning("Could not send outbox message {Id} ({Type}): {Error}", message.Id, message.EventType, e.ToString());
                if (IsRetriable(e))
                {
                    break;
                }

                held.Add(message.AggregateId);
                continue;
            }

            // Not inside the try: a database failure here must roll the batch back, not be counted as a send failure.
            outbox.MarkPublished(message.Id);
            published++;
        }

        return published;
    }

    private void Send(IOutbox.Message message)
    {
        var envelope = serializer.Serialize(message);
        kafka.ProduceAsync(
                KafkaTopics.LoanEvents,
                new Message<string, string> { Key = message.AggregateId.ToString(), Value = envelope })
            .WaitAsync(SendTimeout)
            .GetAwaiter()
            .GetResult();
    }

    /// <summary>Confluent has no <c>RetriableException</c> hierarchy, so the broker's transient error codes are listed.</summary>
    internal static bool IsRetriable(Exception error)
    {
        for (var t = error; t is not null; t = t.InnerException)
        {
            switch (t)
            {
                case TimeoutException:
                case KafkaRetriableException:
                    return true;
                case ProduceException<string, string> p when IsTransient(p.Error.Code):
                    return true;
                case KafkaException k when IsTransient(k.Error.Code):
                    return true;
            }
        }

        return false;
    }

    private static bool IsTransient(ErrorCode code) => code is
        ErrorCode.Local_Transport
        or ErrorCode.Local_AllBrokersDown
        or ErrorCode.Local_MsgTimedOut
        or ErrorCode.Local_TimedOut
        or ErrorCode.NetworkException
        or ErrorCode.RequestTimedOut
        or ErrorCode.LeaderNotAvailable
        or ErrorCode.NotLeaderForPartition
        or ErrorCode.NotEnoughReplicas
        or ErrorCode.NotEnoughReplicasAfterAppend
        or ErrorCode.BrokerNotAvailable
        or ErrorCode.UnknownTopicOrPart;
}
