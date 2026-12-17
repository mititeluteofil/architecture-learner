using Testcontainers.Kafka;
using Testcontainers.PostgreSql;

namespace LoanServicing.LoanService.Bootstrap.Tests;

/// <summary>One Postgres 16 and one Kafka 3.8.0 per test run, started on first use and removed by Testcontainers' reaper.</summary>
internal static class TestInfrastructure
{
    private static readonly Lock Gate = new();
    private static readonly PostgreSqlContainer Postgres = new PostgreSqlBuilder("postgres:16")
        .WithDatabase("loan_servicing").WithUsername("loan_user").WithPassword("loan_pass").Build();
    private static readonly KafkaContainer Kafka = new KafkaBuilder("apache/kafka:3.8.0").Build();

    private static bool _started;

    internal static void Start()
    {
        lock (Gate)
        {
            if (_started)
            {
                return;
            }

            Task.WaitAll(Postgres.StartAsync(), Kafka.StartAsync());
            _started = true;
        }
    }

    /// <summary>The contract's form (infra/CONTRACT.md), which the application turns into a connection string.</summary>
    internal static string DatabaseUrl()
    {
        Start();
        return $"postgres://loan_user:loan_pass@{Postgres.Hostname}:{Postgres.GetMappedPublicPort(5432)}/loan_servicing";
    }

    internal static string KafkaBootstrapServers()
    {
        Start();
        return Kafka.GetBootstrapAddress();
    }
}
