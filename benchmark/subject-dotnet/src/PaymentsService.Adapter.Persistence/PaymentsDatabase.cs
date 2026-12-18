using System.Data;
using Npgsql;

namespace LoanServicing.PaymentsService.Adapter.Persistence;

/// <summary>
/// Stands in for Spring's <c>JdbcClient</c>, <c>TransactionTemplate</c> and the thread-bound transaction of
/// <c>TransactionSynchronizationManager</c> (ADR-0016, ADR-0017). The ambient transaction is an
/// <see cref="AsyncLocal{T}"/>: every SQL helper on the same logical call chain uses its connection.
/// Nested <see cref="InTransaction{T}"/> calls join the outer one (PROPAGATION_REQUIRED); an exception that
/// passes through a joined call marks the transaction rollback-only, and the outer commit then refuses.
/// </summary>
public sealed class PaymentsDatabase : IDisposable
{
    private const int MaxPoolSize = 10;

    private static readonly AsyncLocal<Scope?> Ambient = new();

    private readonly NpgsqlDataSource _dataSource;

    public PaymentsDatabase(string connectionString)
    {
        ArgumentNullException.ThrowIfNull(connectionString);
        var builder = new NpgsqlConnectionStringBuilder(connectionString) { MaxPoolSize = MaxPoolSize };
        _dataSource = NpgsqlDataSource.Create(builder.ConnectionString);
    }

    private sealed class Scope(NpgsqlConnection connection, NpgsqlTransaction transaction, NpgsqlDataSource owner)
    {
        public NpgsqlConnection Connection { get; } = connection;

        public NpgsqlTransaction Transaction { get; } = transaction;

        public NpgsqlDataSource Owner { get; } = owner;

        public bool RollbackOnly { get; set; }
    }

    private Scope? Current => Ambient.Value is { } scope && ReferenceEquals(scope.Owner, _dataSource) ? scope : null;

    /// <summary>Runs <paramref name="action"/> in a READ COMMITTED transaction, or joins the active one.</summary>
    public T InTransaction<T>(Func<T> action) => Run(action, IsolationLevel.ReadCommitted, readOnly: false);

    public void InTransaction(Action action) => InTransaction<object?>(() =>
    {
        action();
        return null;
    });

    /// <summary>
    /// REPEATABLE READ and read only: reads that span several queries and must see one snapshot.
    /// Joins the active transaction when there is one.
    /// </summary>
    public T InReadOnlyTransaction<T>(Func<T> action) => Run(action, IsolationLevel.RepeatableRead, readOnly: true);

    /// <summary>Writes that belong together must not be committed on their own.</summary>
    internal void RequireActive(string what)
    {
        if (Current is null)
        {
            throw new InvalidOperationException($"{what} needs the surrounding use case's transaction, but none is active");
        }
    }

    public int Update(string sql, params (string Name, object? Value)[] parameters)
    {
        using var lease = Lease();
        using var command = lease.CreateCommand(sql, parameters);
        return command.ExecuteNonQuery();
    }

    public List<T> Query<T>(string sql, Func<NpgsqlDataReader, T> map, params (string Name, object? Value)[] parameters)
    {
        using var lease = Lease();
        using var command = lease.CreateCommand(sql, parameters);
        using var reader = command.ExecuteReader();
        var rows = new List<T>();
        while (reader.Read())
        {
            rows.Add(map(reader));
        }

        return rows;
    }

    /// <summary>Exactly one row; anything else is an error.</summary>
    public T Single<T>(string sql, Func<NpgsqlDataReader, T> map, params (string Name, object? Value)[] parameters) =>
        Query(sql, map, parameters).Single();

    public void Dispose() => _dataSource.Dispose();

    private T Run<T>(Func<T> action, IsolationLevel isolation, bool readOnly)
    {
        var existing = Current;
        if (existing is not null)
        {
            try
            {
                return action();
            }
            catch
            {
                existing.RollbackOnly = true;
                throw;
            }
        }

        using var connection = _dataSource.OpenConnection();
        using var transaction = connection.BeginTransaction(isolation);
        if (readOnly)
        {
            using var command = new NpgsqlCommand("SET TRANSACTION READ ONLY", connection, transaction);
            command.ExecuteNonQuery();
        }

        var scope = new Scope(connection, transaction, _dataSource);
        Ambient.Value = scope;
        T result;
        try
        {
            result = action();
        }
        catch
        {
            Ambient.Value = null;
            transaction.Rollback();
            throw;
        }

        Ambient.Value = null;
        if (scope.RollbackOnly)
        {
            transaction.Rollback();
            throw new InvalidOperationException(
                "Transaction silently rolled back because it has been marked as rollback-only");
        }

        try
        {
            transaction.Commit();
        }
        catch
        {
            transaction.Rollback();
            throw;
        }

        return result;
    }

    private Lease Lease()
    {
        var scope = Current;
        return scope is null
            ? new Lease(_dataSource.OpenConnection(), null, ownsConnection: true)
            : new Lease(scope.Connection, scope.Transaction, ownsConnection: false);
    }
}

internal sealed class Lease(NpgsqlConnection connection, NpgsqlTransaction? transaction, bool ownsConnection) : IDisposable
{
    public NpgsqlCommand CreateCommand(string sql, (string Name, object? Value)[] parameters)
    {
        var command = new NpgsqlCommand(sql, connection, transaction);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.Add(new NpgsqlParameter(name, value ?? DBNull.Value));
        }

        return command;
    }

    public void Dispose()
    {
        if (ownsConnection)
        {
            connection.Dispose();
        }
    }
}
