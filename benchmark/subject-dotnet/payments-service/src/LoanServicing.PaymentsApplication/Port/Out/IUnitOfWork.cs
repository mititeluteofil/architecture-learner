namespace LoanServicing.PaymentsApplication.Port.Out;

/// <summary>Runs work in one database transaction, for services that need one transaction per item (the sweepers).</summary>
public interface IUnitOfWork
{
    T InTransaction<T>(Func<T> work);
}
