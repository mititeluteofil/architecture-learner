using System.Globalization;
using Npgsql;

namespace LoanServicing.PaymentsBootstrap.Tests;

/// <summary>Plain Npgsql for assertions; the SQL uses positional parameters ($1, $2).</summary>
internal sealed class TestDb
{
    private readonly NpgsqlDataSource _source;

    internal TestDb(NpgsqlDataSource source)
    {
        _source = source;
    }

    internal void Execute(string sql, params object[] parameters)
    {
        using NpgsqlCommand command = _source.CreateCommand(sql);
        Bind(command, parameters);
        command.ExecuteNonQuery();
    }

    internal long Count(string sql, params object[] parameters)
    {
        using NpgsqlCommand command = _source.CreateCommand(sql);
        Bind(command, parameters);
        return Convert.ToInt64(command.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    internal string Text(string sql, params object[] parameters)
    {
        using NpgsqlCommand command = _source.CreateCommand(sql);
        Bind(command, parameters);
        return Convert.ToString(command.ExecuteScalar(), CultureInfo.InvariantCulture)!;
    }

    internal Guid Uuid(string sql, params object[] parameters) => Guid.Parse(Text(sql, parameters));

    private static void Bind(NpgsqlCommand command, object[] parameters)
    {
        foreach (object value in parameters)
        {
            command.Parameters.Add(new NpgsqlParameter { Value = value });
        }
    }
}
