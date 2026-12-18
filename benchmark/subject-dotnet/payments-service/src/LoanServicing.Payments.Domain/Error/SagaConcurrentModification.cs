using System.Globalization;

namespace LoanServicing.Payments.Domain.Error;

/// <summary>The saga changed since it was read (optimistic lock); retry.</summary>
public sealed class SagaConcurrentModification(string sagaId, long expectedVersion)
    : DomainException("concurrent-modification", string.Create(CultureInfo.InvariantCulture,
        $"Saga {sagaId} was modified concurrently (expected version {expectedVersion})"));
