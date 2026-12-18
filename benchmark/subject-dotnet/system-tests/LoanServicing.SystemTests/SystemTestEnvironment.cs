using DotNet.Testcontainers.Configurations;
using DotNet.Testcontainers.Builders;
using Confluent.Kafka;
using LoanServicing.Payments.Host;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Npgsql;
using Testcontainers.Kafka;
using Testcontainers.PostgreSql;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace LoanServicing.SystemTests;

/// <summary>
/// One Postgres and one Kafka for the whole test run, and the two services started as separate hosts in it
/// (separate connection strings, separate configuration files, separate consumer groups), the way two deployments
/// would be.
/// </summary>
public static class SystemTestEnvironment
{
    private static readonly PostgreSqlContainer Postgres = new PostgreSqlBuilder("postgres:16-alpine")
        .WithResourceMapping(
            File.ReadAllBytes(RepoRoot.Path("infra", "docker", "db", "init", "01-payments-role.sql")),
            FilePath.Of("/docker-entrypoint-initdb.d/01-payments-role.sql"))
        .Build();

    private static readonly KafkaContainer Kafka = new KafkaBuilder("apache/kafka:3.8.0").Build();

    private static readonly NpgsqlDataSource AdminSource;

    static SystemTestEnvironment()
    {
        Task.WaitAll(Postgres.StartAsync(), Kafka.StartAsync());
        AdminSource = NpgsqlDataSource.Create(Postgres.GetConnectionString());
        // The payments role owns its schema but may not CREATE SCHEMA (not even IF NOT EXISTS, which DbUp issues for
        // its journal), so the superuser migrates it once here, into that schema, and grants the role the tables.
        // The payments host then runs with migrations off.
        LoanServicing.Payments.Adapter.Persistence.DatabaseMigrator.Migrate(
            Postgres.GetConnectionString() + ";Search Path=payments",
            RepoRoot.Path("infra", "docker", "db", "migrations", "payments"), "payments");
        Admin().Execute("GRANT ALL ON ALL TABLES IN SCHEMA payments TO payments");
    }

    public static string KafkaBootstrapServers => Kafka.GetBootstrapAddress();

    /// <summary>The container's superuser: sees both schemas, so tests can check what each service stored.</summary>
    public static AdminDb Admin() => new(AdminSource);

    /// <summary>loan-service as the superuser (the compose setup does the same), in schema <c>loan</c>.</summary>
    public static WebApplicationFactory<Program> StartLoanService() => new LoanHost();

    /// <summary>
    /// payments-service as its own database user in schema <c>payments</c>. The saga waits a few seconds, not five
    /// minutes, so the test can watch the sweeper resend.
    /// </summary>
    public static WebApplicationFactory<PaymentsServiceApplication> StartPaymentsService() => new PaymentsHost();

    public static IProducer<string, string> Producer() =>
        new ProducerBuilder<string, string>(new ProducerConfig
        {
            BootstrapServers = KafkaBootstrapServers,
            Acks = Acks.All,
        }).Build();

    private static string PaymentsConnectionString() =>
        new NpgsqlConnectionStringBuilder(Postgres.GetConnectionString())
        {
            Username = "payments",
            Password = "payments",
        }.ConnectionString;

    private sealed class LoanHost : WebApplicationFactory<Program>
    {
        public LoanHost()
        {
            UseKestrel(0);
            StartServer();
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseSetting("PORT", "0");
            builder.UseSetting("ConnectionStrings:Loan", Postgres.GetConnectionString());
            builder.UseSetting("Loan:Migrations:Enabled", "true");
            builder.UseSetting("Loan:Migrations:Location", RepoRoot.Path("infra", "docker", "db", "migrations", "loan"));
            builder.UseSetting("KAFKA_BOOTSTRAP_SERVERS", KafkaBootstrapServers);
            builder.UseSetting("Loan:Outbox:Relay:IntervalMs", "200");
        }
    }

    private sealed class PaymentsHost : WebApplicationFactory<PaymentsServiceApplication>
    {
        public PaymentsHost()
        {
            UseKestrel(0);
            StartServer();
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseSetting("PORT", "0");
            builder.UseSetting("ConnectionStrings:Payments", PaymentsConnectionString());
            builder.UseSetting("Payments:Migrations:Enabled", "false");
            builder.UseSetting("KAFKA_BOOTSTRAP_SERVERS", KafkaBootstrapServers);
            builder.UseSetting("Payments:Outbox:Relay:IntervalMs", "200");
            builder.UseSetting("Payments:Sweeper:IntervalMs", "500");
            builder.UseSetting("Payments:Refunds:IntervalMs", "300");
            builder.UseSetting("Payments:Saga:Timeout", "PT4S");
            builder.UseSetting("Payments:Saga:MaxResends", "20");
        }
    }
}

/// <summary>Finds the repository root by walking up to the solution file.</summary>
internal static class RepoRoot
{
    public static string Path(params string[] parts)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(System.IO.Path.Combine(dir.FullName, "LoanServicing.slnx")))
        {
            dir = dir.Parent;
        }

        return System.IO.Path.Combine(
            [dir?.FullName ?? throw new InvalidOperationException("LoanServicing.slnx not found"), .. parts]);
    }
}

/// <summary>A few synchronous queries as the superuser; <c>@name</c> parameters.</summary>
public sealed class AdminDb(NpgsqlDataSource source)
{
    public long Count(string sql, params (string Name, object Value)[] parameters) => Single<long>(sql, parameters);

    public T Single<T>(string sql, params (string Name, object Value)[] parameters) =>
        Query(sql, r => r.GetFieldValue<T>(0), parameters).Single();

    public T? SingleOrDefault<T>(string sql, params (string Name, object Value)[] parameters) =>
        Query(sql, r => r.GetFieldValue<T>(0), parameters).SingleOrDefault();

    public List<T> Query<T>(string sql, Func<NpgsqlDataReader, T> map, params (string Name, object Value)[] parameters)
    {
        using var command = source.CreateCommand(sql);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.Add(new NpgsqlParameter(name, value));
        }

        using var reader = command.ExecuteReader();
        var rows = new List<T>();
        while (reader.Read())
        {
            rows.Add(map(reader));
        }

        return rows;
    }

    public int Execute(string sql, params (string Name, object Value)[] parameters)
    {
        using var command = source.CreateCommand(sql);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.Add(new NpgsqlParameter(name, value));
        }

        return command.ExecuteNonQuery();
    }
}

/// <summary>Awaitility's <c>untilAsserted</c>: polls an assertion until it holds, optionally for a while after.</summary>
public static class Eventually
{
    public static async Task Assert(TimeSpan atMost, Action check, TimeSpan? during = null, TimeSpan? poll = null)
    {
        var interval = poll ?? TimeSpan.FromMilliseconds(200);
        var deadline = DateTime.UtcNow + atMost;
        while (true)
        {
            try
            {
                check();
                break;
            }
            catch (Exception) when (DateTime.UtcNow < deadline)
            {
                await Task.Delay(interval);
            }
        }

        if (during is not null)
        {
            var holdUntil = DateTime.UtcNow + during.Value;
            while (DateTime.UtcNow < holdUntil)
            {
                await Task.Delay(interval);
                check();
            }
        }
    }
}

/// <summary>Orders the tests of a class by <see cref="OrderAttribute"/> (xUnit has no built-in equivalent).</summary>
public sealed class OrderedByAttributeOrderer : Xunit.Sdk.ITestCaseOrderer
{
    public const string TypeName = "LoanServicing.SystemTests.OrderedByAttributeOrderer";
    public const string AssemblyName = "LoanServicing.SystemTests";

    public IEnumerable<TTestCase> OrderTestCases<TTestCase>(IEnumerable<TTestCase> testCases)
        where TTestCase : Xunit.Abstractions.ITestCase =>
        testCases.OrderBy(t => t.TestMethod.Method
            .GetCustomAttributes(typeof(OrderAttribute).AssemblyQualifiedName!)
            .Select(a => (int)a.GetConstructorArguments().First())
            .FirstOrDefault());
}

[AttributeUsage(AttributeTargets.Method)]
public sealed class OrderAttribute(int position) : Attribute
{
    public int Position { get; } = position;
}
