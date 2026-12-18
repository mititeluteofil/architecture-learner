using System.Data;
using Npgsql;

namespace LoanServicing.PaymentsAdapterPersistence;

/// <summary>
/// The <c>TransactionTemplate</c> analogue. <c>PROPAGATION_REQUIRED</c>: work joins the transaction that is open on this
/// logical call chain, or opens one (READ COMMITTED) and commits it, or rolls it back and rethrows. The open transaction is
/// kept in an <see cref="AsyncLocal{T}"/> that <see cref="JdbcClient"/> reads. <c>TransactionScope</c> is not used: several
/// pooled connections in one scope would escalate to a distributed transaction.
/// </summary>
public sealed class TransactionTemplate : ITransactionRunner
{
    private static readonly AsyncLocal<AmbientTransaction?> Open = new();

    private readonly NpgsqlDataSource _source;

    public TransactionTemplate(NpgsqlDataSource source)
    {
        _source = source;
    }

    /// <summary>The transaction open for <paramref name="source"/> on this call chain, if any.</summary>
    internal static AmbientTransaction? CurrentFor(NpgsqlDataSource source) => Open.Value is { } ambient && ambient.Source == source ? ambient : null;

    public T Execute<T>(Func<T> work)
    {
        ArgumentNullException.ThrowIfNull(work);
        if (CurrentFor(_source) is not null)
        {
            return work();
        }

        AmbientTransaction? previous = Open.Value;
        using NpgsqlConnection connection = _source.OpenConnection();
        using NpgsqlTransaction transaction = connection.BeginTransaction(IsolationLevel.ReadCommitted);
        Open.Value = new AmbientTransaction(_source, connection, transaction);
        try
        {
            T result = work();
            transaction.Commit();
            return result;
        }
        catch
        {
            try
            {
                transaction.Rollback();
            }
            catch (Exception rollbackFailure) when (rollbackFailure is InvalidOperationException or NpgsqlException)
            {
                // The original failure is the one to report.
            }

            throw;
        }
        finally
        {
            Open.Value = previous;
        }
    }

    public void Execute(Action work)
    {
        ArgumentNullException.ThrowIfNull(work);
        Execute<object?>(() =>
        {
            work();
            return null;
        });
    }
}

/// <summary>The transaction open on a call chain, with its connection.</summary>
internal sealed record AmbientTransaction(NpgsqlDataSource Source, NpgsqlConnection Connection, NpgsqlTransaction Transaction);
