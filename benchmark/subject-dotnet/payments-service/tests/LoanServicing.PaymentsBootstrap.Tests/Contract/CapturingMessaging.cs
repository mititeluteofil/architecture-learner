using System.Collections.Concurrent;
using LoanServicing.PaymentsAdapterMessaging;

namespace LoanServicing.PaymentsBootstrap.Tests.Contract;

/// <summary>
/// The tests supply their own broker stand-in (ADR-0025). It is the relay's <see cref="IEventSender"/>, so everything the
/// outbox relay would put on a topic lands in a queue per topic, and <see cref="Receive"/> reads from that queue.
/// Everything before the relay is real: the use case, the database, the outbox row and the envelope serializer.
/// </summary>
internal sealed class CapturingMessaging : IEventSender
{
    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(20);

    private readonly ConcurrentDictionary<string, BlockingCollection<(string Key, string Value)>> _topics = new();

    /// <summary>Forget what earlier tests left behind.</summary>
    public void Clear() => _topics.Clear();

    private BlockingCollection<(string Key, string Value)> Queue(string topic) =>
        _topics.GetOrAdd(topic, _ => new BlockingCollection<(string Key, string Value)>());

    public void Send(string topic, string key, string value) => Queue(topic).Add((key, value));

    /// <summary>The next message on <paramref name="topic"/>, or null when none arrives in time.</summary>
    public (string Key, string Value)? Receive(string topic, TimeSpan? timeout = null) =>
        Queue(topic).TryTake(out (string Key, string Value) message, timeout ?? DefaultTimeout) ? message : null;
}
