namespace LoanServicing.Payments.Application.Port.Out;

/// <summary>Runs work in one transaction (joins one that is already running). Owned by the host, like loan-service.</summary>
public interface IUnitOfWork
{
    T InTransaction<T>(Func<T> work);

    void InTransaction(Action work) =>
        InTransaction<object?>(() =>
        {
            work();
            return null;
        });
}
