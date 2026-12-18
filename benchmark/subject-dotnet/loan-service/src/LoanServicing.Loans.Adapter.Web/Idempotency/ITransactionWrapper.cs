namespace LoanServicing.Loans.Adapter.Web.Idempotency;

/// <summary>
/// Runs the find / action / save of an idempotent request as one unit, so a stored response and the work it
/// describes commit together. The host supplies the real one; <see cref="TransactionWrapper.None"/> runs directly.
/// </summary>
public interface ITransactionWrapper
{
    T InTransaction<T>(Func<T> work);
}

public static class TransactionWrapper
{
    public static readonly ITransactionWrapper None = new NoTransaction();

    private sealed class NoTransaction : ITransactionWrapper
    {
        public T InTransaction<T>(Func<T> work) => work();
    }
}
