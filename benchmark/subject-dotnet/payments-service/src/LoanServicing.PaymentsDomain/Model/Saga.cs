using LoanServicing.PaymentsDomain.Saga;

namespace LoanServicing.PaymentsDomain.Model;

/// <summary>
/// The persisted shape of a payment's allocation saga: id, payment, state, deadline and optimistic-lock version
/// (ADR-0023). <c>Deadline</c> is when the sweeper acts next, or null when nothing is due.
/// </summary>
public sealed record Saga
{
    public Saga(SagaId id, PaymentId paymentId, SagaState state, DateTimeOffset? deadline, long version)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(paymentId);
        ArgumentNullException.ThrowIfNull(state);
        Id = id;
        PaymentId = paymentId;
        State = state;
        Deadline = deadline;
        Version = version;
    }

    public SagaId Id { get; }

    public PaymentId PaymentId { get; }

    public SagaState State { get; }

    public DateTimeOffset? Deadline { get; }

    public long Version { get; }

    public static Saga Start(SagaId id, PaymentId paymentId) => new(id, paymentId, new SagaState.Received(), null, 0);

    public Saga MoveTo(SagaState next, DateTimeOffset? newDeadline) => new(Id, PaymentId, next, newDeadline, Version);

    public bool IsDue(DateTimeOffset now) => Deadline is { } deadline && deadline <= now;
}
