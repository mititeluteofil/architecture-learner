#pragma warning disable CA2255 // The module initializer is the point: it must run before any host is built.
using System.Runtime.CompilerServices;
using LoanServicing.LoanService.Bootstrap.Tests;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.CommandLine;
using Microsoft.Extensions.Configuration.Memory;

[assembly: HostingStartup(typeof(TestInfrastructureStartup))]

namespace LoanServicing.LoanService.Bootstrap.Tests;

/// <summary>
/// Counterpart of Java's <c>TestInfrastructureEnvironmentPostProcessor</c> in <c>spring.factories</c>. It lets every test
/// that starts the whole application (<c>WebApplicationFactory&lt;Program&gt;</c> or
/// <c>LoanServiceApplication.Build</c>) run with no database or Kafka settings of its own: it starts the shared
/// containers and provides the contract's <c>DATABASE_URL</c> and <c>KAFKA_BOOTSTRAP_SERVERS</c>, applies the real
/// migrations, and switches the relay and janitor off in effect (an hour between runs). A test that wants the relay
/// calls it directly, or overrides <c>Loan:Outbox:Relay:*</c> on the command line, which ranks above this.
/// </summary>
public sealed class TestInfrastructureStartup : IHostingStartup
{
    private const string AssembliesVariable = "ASPNETCORE_HOSTINGSTARTUPASSEMBLIES";

    [ModuleInitializer]
    internal static void Register() =>
        Environment.SetEnvironmentVariable(AssembliesVariable, typeof(TestInfrastructureStartup).Assembly.GetName().Name);

    public void Configure(IWebHostBuilder builder) =>
        builder.ConfigureAppConfiguration((_, configuration) =>
        {
            var source = new MemoryConfigurationSource
            {
                InitialData = new Dictionary<string, string?>
                {
                    ["DATABASE_URL"] = TestInfrastructure.DatabaseUrl(),
                    ["KAFKA_BOOTSTRAP_SERVERS"] = TestInfrastructure.KafkaBootstrapServers(),
                    ["Loan:Migrations:Enabled"] = "true",
                    ["Loan:Migrations:Location"] = Path.Combine(AppContext.BaseDirectory, "migrations", "loan"),
                    ["Loan:Outbox:Relay:InitialDelay"] = "01:00:00",
                    ["Loan:Outbox:Relay:Interval"] = "01:00:00",
                    ["Loan:Outbox:Janitor:InitialDelay"] = "01:00:00",
                },
            };
            // Above the settings files and environment, below the application's command-line arguments (the last such source).
            var commandLine = configuration.Sources.ToList().FindLastIndex(s => s is CommandLineConfigurationSource);
            if (commandLine < 0)
            {
                configuration.Sources.Add(source);
            }
            else
            {
                configuration.Sources.Insert(commandLine, source);
            }
        });
}
