using Npgsql;

namespace LoanServicing.Payments.Adapter.Persistence;

/// <summary>
/// A small hand-written helper over Npgsql (the JdbcClient analogue, ADR-0017). Statements use named
/// <c>@parameters</c>. Inside a <see cref="TransactionTemplate"/> they run on its connection; otherwise each
/// statement gets its own pooled connection and autocommits.
/// </summary>
public sealed class PgClient(NpgsqlDataSource dataSource)
{
    public int Execute(string sql, params (string Name, object? Value)[] parameters) =>
        Run(sql, parameters, command => command.ExecuteNonQuery());

    public List<T> Query<T>(string sql, Func<NpgsqlDataReader, T> map, params (string Name, object? Value)[] parameters) =>
        Run(sql, parameters, command =>
        {
            using var reader = command.ExecuteReader();
            var rows = new List<T>();
            while (reader.Read())
            {
                rows.Add(map(reader));
            }

            return rows;
        });

    public T? QuerySingleOrDefault<T>(string sql, Func<NpgsqlDataReader, T> map,
        params (string Name, object? Value)[] parameters) =>
        Query(sql, map, parameters).SingleOrDefault();

    private T Run<T>(string sql, (string Name, object? Value)[] parameters, Func<NpgsqlCommand, T> action)
    {
        var ambient = TransactionTemplate.Current;
        if (ambient is not null)
        {
            using var command = Create(ambient.Connection, sql, parameters);
            command.Transaction = ambient.Transaction;
            return action(command);
        }

        using var connection = dataSource.OpenConnection();
        using var own = Create(connection, sql, parameters);
        return action(own);
    }

    private static NpgsqlCommand Create(NpgsqlConnection connection, string sql,
        (string Name, object? Value)[] parameters)
    {
        var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in parameters)
        {
            command.Parameters.Add(new NpgsqlParameter(name, Normalise(value)));
        }

        return command;
    }

    // Npgsql only writes timestamptz from an offset-0 value; null must be DBNull.
    private static object Normalise(object? value) => value switch
    {
        null => DBNull.Value,
        DateTimeOffset at => at.ToUniversalTime(),
        _ => value,
    };
}
