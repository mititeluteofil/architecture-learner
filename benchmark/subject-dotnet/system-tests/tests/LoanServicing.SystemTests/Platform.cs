using LoanServicing.LoanBootstrap;
using LoanServicing.PaymentsBootstrap;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Npgsql;
using Testcontainers.Kafka;
using Testcontainers.PostgreSql;

namespace LoanServicing.SystemTests;

/// <summary>
/// The deployment under test: one Postgres (the real <c>01-schemas.sql</c>: two schemas, two users) and one Kafka
/// broker, with loan-service and payments-service each started in its own host. Containers are shared by the whole
/// test run; the services are started and stopped by the tests.
/// </summary>
internal static class Platform
{
    private sealed record Infrastructure(string PostgresHost, int PostgresPort, string KafkaServers);

    private static readonly Lazy<Infrastructure> Started = new(Start, LazyThreadSafetyMode.ExecutionAndPublication);

    private static Infrastructure Start()
    {
        string init = Path.Combine(AppContext.BaseDirectory, "init", "01-schemas.sql");
#pragma warning disable CS0618 // the FilePath overload has no public way to build a path yet
        var postgres = new PostgreSqlBuilder("postgres:16-alpine")
            .WithDatabase("loans").WithUsername("postgres").WithPassword("postgres")
            .WithResourceMapping(File.ReadAllBytes(init), "/docker-entrypoint-initdb.d/01-schemas.sql")
            .Build();
#pragma warning restore CS0618
        var kafka = new KafkaBuilder("apache/kafka:3.8.0").Build();
        Task.WhenAll(postgres.StartAsync(), kafka.StartAsync()).GetAwaiter().GetResult();
        return new Infrastructure(postgres.Hostname, postgres.GetMappedPublicPort(5432),
            new Uri(kafka.GetBootstrapAddress()).Authority);
    }

    private static string ConnectionString(string user) => new NpgsqlConnectionStringBuilder
    {
        Host = Started.Value.PostgresHost,
        Port = Started.Value.PostgresPort,
        Database = "loans",
        Username = user,
        Password = user,
        Pooling = false,
    }.ConnectionString;

    private static string DatabaseUrl(string user) =>
        $"postgres://{user}:{user}@{Started.Value.PostgresHost}:{Started.Value.PostgresPort}/loans";

    internal static NpgsqlConnection Connect(string user)
    {
        var connection = new NpgsqlConnection(ConnectionString(user));
        connection.Open();
        return connection;
    }

    internal static Service<LoanServiceApplication> StartLoan() =>
        new(new Factory<LoanServiceApplication>(new Dictionary<string, string>
        {
            ["DATABASE_URL"] = DatabaseUrl("loan"),
            ["migrations.location"] = Path.Combine(AppContext.BaseDirectory, "migrations", "loan"),
            ["KAFKA_BOOTSTRAP_SERVERS"] = Started.Value.KafkaServers,
            ["loan.messaging.commands.group-id"] = "loan-service",
            ["loan.outbox.relay.interval"] = "PT0.1S",
            ["loan.messaging.retry.initial-interval"] = "PT0.1S",
            ["loan.messaging.retry.max-interval"] = "PT0.5S",
        }));

    internal static Service<PaymentsServiceApplication> StartPayments() =>
        new(new Factory<PaymentsServiceApplication>(new Dictionary<string, string>
        {
            ["DATABASE_URL"] = DatabaseUrl("payments"),
            ["migrations.location"] = Path.Combine(AppContext.BaseDirectory, "migrations", "payments"),
            ["KAFKA_BOOTSTRAP_SERVERS"] = Started.Value.KafkaServers,
            ["payments.messaging.group-id"] = "payments-service",
            ["payments.outbox.relay.interval"] = "PT0.1S",
            ["payments.messaging.retry.initial-interval"] = "PT0.1S",
            ["payments.messaging.retry.max-interval"] = "PT0.5S",
            ["payments.sagas.sweep-interval"] = "PT0.5S",
            ["payments.sagas.refund-interval"] = "PT0.3S",
        }));

    internal static long Count(string user, string sql, params object[] args)
    {
        using NpgsqlConnection connection = Connect(user);
        using NpgsqlCommand command = Command(connection, sql, args);
        return Convert.ToInt64(command.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture);
    }

    internal static void Update(string user, string sql, params object[] args)
    {
        using NpgsqlConnection connection = Connect(user);
        using NpgsqlCommand command = Command(connection, sql, args);
        command.ExecuteNonQuery();
    }

    internal static NpgsqlCommand Command(NpgsqlConnection connection, string sql, params object[] args)
    {
        var command = new NpgsqlCommand(sql, connection);
        foreach (object arg in args)
        {
            command.Parameters.Add(new NpgsqlParameter { Value = arg });
        }

        return command;
    }

    /// <summary>A service on a random Kestrel port; disposing it stops the host.</summary>
    internal sealed class Service<T> : IDisposable where T : class
    {
        private readonly Factory<T> _factory;
        private readonly HttpClient _client;

        internal Service(Factory<T> factory)
        {
            _factory = factory;
            _client = factory.CreateClient(); // starts the host, with its migrations
            Port = _client.BaseAddress!.Port;
        }

        internal int Port { get; }

        public void Dispose()
        {
            _client.Dispose();
            _factory.Dispose();
        }
    }

    internal sealed class Factory<T> : WebApplicationFactory<T> where T : class
    {
        private readonly IReadOnlyDictionary<string, string> _settings;

        internal Factory(IReadOnlyDictionary<string, string> settings)
        {
            _settings = settings;
            UseKestrel(0);
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            foreach ((string key, string value) in _settings)
            {
                builder.UseSetting(key, value);
            }
        }
    }
}
