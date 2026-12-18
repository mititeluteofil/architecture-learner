using Npgsql;

namespace LoanServicing.Payments.Adapter.Persistence;

/// <summary>
/// Runs work in one database transaction (Spring's TransactionTemplate with PROPAGATION_REQUIRED). The connection
/// and transaction are kept in an <see cref="AsyncLocal{T}"/> that <see cref="PgClient"/> picks up; a nested call
/// joins the open transaction. Unlike Spring's ThreadLocal, the ambient value flows to child tasks and threads
/// unless <see cref="ExecutionContext.SuppressFlow"/> is used.
/// </summary>
public sealed class TransactionTemplate(NpgsqlDataSource dataSource)
{
    private static readonly AsyncLocal<Ambient?> CurrentAmbient = new();

    internal static Ambient? Current => CurrentAmbient.Value;

    public T Execute<T>(Func<T> work)
    {
        if (CurrentAmbient.Value is not null)
        {
            return work();
        }

        using var connection = dataSource.OpenConnection();
        using var transaction = connection.BeginTransaction();
        CurrentAmbient.Value = new Ambient(connection, transaction);
        try
        {
            var result = work();
            transaction.Commit();
            return result;
        }
        finally
        {
            // Disposing an uncommitted transaction rolls it back.
            CurrentAmbient.Value = null;
        }
    }

    public void Execute(Action work) => Execute<object?>(() =>
    {
        work();
        return null;
    });

    internal sealed record Ambient(NpgsqlConnection Connection, NpgsqlTransaction Transaction);
}
