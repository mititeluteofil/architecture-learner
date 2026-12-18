using Npgsql;

namespace LoanServicing.PaymentsAdapterPersistence;

/// <summary>
/// The <c>JdbcClient</c> analogue over a data source, with <c>@name</c> parameters. It uses the connection of the open
/// <see cref="TransactionTemplate"/> transaction, otherwise its own autocommit connection per statement.
/// </summary>
public sealed class JdbcClient
{
    private readonly NpgsqlDataSource _source;

    public JdbcClient(NpgsqlDataSource source)
    {
        _source = source;
    }

    public List<T> Query<T>(string sql, Action<NpgsqlParameterCollection>? parameters, Func<NpgsqlDataReader, T> map)
    {
        ArgumentNullException.ThrowIfNull(map);
        return Run(sql, parameters, command =>
        {
            using NpgsqlDataReader reader = command.ExecuteReader();
            var rows = new List<T>();
            while (reader.Read())
            {
                rows.Add(map(reader));
            }

            return rows;
        });
    }

    /// <summary>The one row of the result; anything else is an error.</summary>
    public T Single<T>(string sql, Action<NpgsqlParameterCollection>? parameters, Func<NpgsqlDataReader, T> map)
    {
        List<T> rows = Query(sql, parameters, map);
        return rows.Count == 1 ? rows[0] : throw new InvalidOperationException("Expected one row but got " + rows.Count);
    }

    /// <summary>Runs a statement and returns the number of rows it changed.</summary>
    public int Update(string sql, Action<NpgsqlParameterCollection>? parameters = null) =>
        Run(sql, parameters, command => command.ExecuteNonQuery());

    private T Run<T>(string sql, Action<NpgsqlParameterCollection>? parameters, Func<NpgsqlCommand, T> execute)
    {
        if (TransactionTemplate.CurrentFor(_source) is { } ambient)
        {
            using NpgsqlCommand command = new(sql, ambient.Connection, ambient.Transaction);
            parameters?.Invoke(command.Parameters);
            return execute(command);
        }

        using NpgsqlConnection connection = _source.OpenConnection();
        using NpgsqlCommand own = new(sql, connection);
        parameters?.Invoke(own.Parameters);
        return execute(own);
    }
}

/// <summary>Parameter helpers: <c>null</c> becomes SQL NULL.</summary>
public static class ParameterExtensions
{
    public static NpgsqlParameterCollection Set(this NpgsqlParameterCollection parameters, string name, object? value)
    {
        parameters.AddWithValue(name, value ?? DBNull.Value);
        return parameters;
    }
}
