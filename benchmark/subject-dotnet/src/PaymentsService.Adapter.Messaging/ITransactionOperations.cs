namespace LoanServicing.PaymentsService.Adapter.Messaging;

/// <summary>Counterpart of Spring's <c>TransactionOperations</c>: runs the action in one transaction.</summary>
public interface ITransactionOperations
{
    T Execute<T>(Func<T> action);

    /// <summary>Runs the action directly, with no transaction.</summary>
    static ITransactionOperations WithoutTransaction { get; } = new NoTransaction();

    private sealed class NoTransaction : ITransactionOperations
    {
        public T Execute<T>(Func<T> action) => action();
    }
}
