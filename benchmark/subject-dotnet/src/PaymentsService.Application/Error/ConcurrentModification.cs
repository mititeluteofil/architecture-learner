namespace LoanServicing.PaymentsService.Application.Error;

/// <summary>
/// The saga was changed by someone else between loading and saving (optimistic lock, as ADR-0019 in loan-service).
/// Not a domain error: a message consumer retries it (ADR-0024).
/// </summary>
public sealed class ConcurrentModification : Exception
{
    public const string ErrorCode = "concurrent-modification";

    public Guid SagaId { get; }

    public ConcurrentModification(Guid sagaId)
        : base($"Saga {sagaId} was modified concurrently; retry")
    {
        SagaId = sagaId;
    }

    public string Code => ErrorCode;
}
