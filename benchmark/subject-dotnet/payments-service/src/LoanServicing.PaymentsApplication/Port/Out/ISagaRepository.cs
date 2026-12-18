using LoanServicing.PaymentsDomain.Model;

namespace LoanServicing.PaymentsApplication.Port.Out;

public interface ISagaRepository
{
    void Insert(Saga saga);

    Saga? FindByPaymentId(PaymentId paymentId);

    /// <summary>Loads and locks the saga for the rest of the transaction, so replies and the sweeper take turns.</summary>
    Saga? LockById(SagaId id);

    /// <summary>Writes the new state; fails with ConcurrentModification if the stored version is not <c>saga.Version</c>.</summary>
    void Update(Saga saga);

    IReadOnlyList<SagaId> FindDueAwaitingLoan(DateTimeOffset now, int limit);

    IReadOnlyList<SagaId> FindDueRefunds(DateTimeOffset now, int limit);
}
