using LoanServicing.Payments.Application.Port.Out;
using LoanServicing.Payments.Domain.Event;

namespace LoanServicing.Payments.Adapter.Persistence;

/// <summary>
/// Writes the saga's messages into <c>outbox</c> inside the caller's transaction instead of sending them
/// (ADR-0020). The relay sorts by <c>occurred_at</c>, so rows written in one transaction are kept 1 microsecond
/// apart to keep their order.
/// </summary>
public sealed class OutboxWriter(PostgresOutbox outbox, TimeProvider clock, IEnvelopeBuilder envelopes)
    : ISagaMessages
{
    private readonly object _gate = new();
    private DateTimeOffset _last = DateTimeOffset.UnixEpoch;

    public void SendApplyPayment(ISagaMessages.ApplyPaymentToLoan command)
    {
        var at = Next();
        Append(envelopes.ApplyPaymentToLoan(command, at), at);
    }

    public void Publish(PaymentEvent paymentEvent)
    {
        var at = Next();
        Append(envelopes.Event(paymentEvent, Guid.NewGuid(), at), at);
    }

    private void Append(IEnvelopeBuilder.Built built, DateTimeOffset at) =>
        outbox.Append(Guid.NewGuid(), built.Topic, built.Key, built.Type, built.EnvelopeJson, built.HeadersJson, at);

    private DateTimeOffset Next()
    {
        lock (_gate)
        {
            var now = clock.GetUtcNow().UtcDateTime;
            var truncated = new DateTimeOffset(now.Ticks - now.Ticks % TimeSpan.TicksPerMicrosecond, TimeSpan.Zero);
            _last = truncated > _last ? truncated : _last.AddTicks(TimeSpan.TicksPerMicrosecond);
            return _last;
        }
    }
}
