using Confluent.Kafka;
using LoanServicing.PaymentsApplication.Port.Out;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using static LoanServicing.PaymentsApplication.Port.Out.IOutboxStore;

namespace LoanServicing.PaymentsAdapterMessaging;

/// <summary>
/// Polls the outbox and sends unpublished events to Kafka (ADR-0020). Delivery is at-least-once: if the process dies
/// after a send but before the batch commits, the rows are sent again with the same envelope <c>id</c>.
/// </summary>
public sealed class OutboxRelay
{
    internal const int BatchSize = 100;

    /// <summary>Error codes of librdkafka that mean "try again later": the stand-in for Java's <c>RetriableException</c>.</summary>
    private static readonly HashSet<ErrorCode> Retriable =
    [
        ErrorCode.Local_MsgTimedOut,
        ErrorCode.Local_TimedOut,
        ErrorCode.Local_Transport,
        ErrorCode.Local_AllBrokersDown,
        ErrorCode.RequestTimedOut,
        ErrorCode.NetworkException,
        ErrorCode.BrokerNotAvailable,
        ErrorCode.LeaderNotAvailable,
        ErrorCode.NotLeaderForPartition,
        ErrorCode.NotEnoughReplicas,
        ErrorCode.NotEnoughReplicasAfterAppend,
        ErrorCode.UnknownTopicOrPart,
        ErrorCode.KafkaStorageError,
    ];

    private readonly IOutboxStore _store;
    private readonly IEventSender _sender;
    private readonly EventEnvelopeSerializer _serializer;
    private readonly Func<OutboxMessage, string> _router;
    private readonly ILogger _log;

    /// <summary>Every message goes to one topic.</summary>
    public OutboxRelay(IOutboxStore store, IEventSender sender, EventEnvelopeSerializer serializer, string topic, ILogger<OutboxRelay>? log = null)
        : this(store, sender, serializer, _ => topic, log)
    {
    }

    /// <summary>The topic is chosen per message, for an outbox that carries events and replies (ADR-0021).</summary>
    public OutboxRelay(IOutboxStore store, IEventSender sender, EventEnvelopeSerializer serializer, Func<OutboxMessage, string> router, ILogger<OutboxRelay>? log = null)
    {
        _store = store;
        _sender = sender;
        _serializer = serializer;
        _router = router;
        _log = log ?? NullLogger<OutboxRelay>.Instance;
    }

    public void Relay()
    {
        try
        {
            _store.RelayBatch(BatchSize, SendBatch);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            _log.LogWarning(e, "Outbox relay run failed; it will be retried");
        }
    }

    /// <summary>
    /// A failed send counts an attempt and holds back the rest of that loan's events in this batch, so a loan's
    /// events never arrive out of order. If the broker looks unavailable the whole batch stops.
    /// </summary>
    internal void SendBatch(IReadOnlyList<OutboxMessage> messages, IOutcomes outcomes)
    {
        var blockedLoans = new HashSet<Guid>();
        foreach (OutboxMessage message in messages)
        {
            if (blockedLoans.Contains(message.AggregateId))
            {
                continue;
            }

            try
            {
                _sender.Send(_router(message), message.AggregateId.ToString(), _serializer.Serialize(message));
                outcomes.Published(message.Id);
            }
            catch (OperationCanceledException)
            {
                // The interrupt of Java: stop without counting an attempt.
                return;
            }
            catch (Exception e)
            {
                outcomes.Failed(message.Id);
                blockedLoans.Add(message.AggregateId);
                _log.LogWarning(e, "Could not send outbox message {Id} ({Type}), attempt {Attempt}", message.Id, message.EventType, message.Attempts + 1);
                if (BrokerUnavailable(e))
                {
                    return;
                }
            }
        }
    }

    private static bool BrokerUnavailable(Exception e)
    {
        for (Exception? t = e; t is not null; t = t.InnerException)
        {
            if (t is TimeoutException || (t is KafkaException kafka && Retriable.Contains(kafka.Error.Code)))
            {
                return true;
            }
        }

        return false;
    }
}
