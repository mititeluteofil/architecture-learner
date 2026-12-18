#pragma warning disable CA2255 // The module initializer is the point: it must run before any host is built.
using System.Runtime.CompilerServices;
using LoanServicing.PaymentsService.Bootstrap.Tests;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.CommandLine;
using Microsoft.Extensions.Configuration.Memory;

[assembly: HostingStartup(typeof(TestInfrastructureStartup))]

namespace LoanServicing.PaymentsService.Bootstrap.Tests;

/// <summary>
/// Counterpart of Java's <c>TestInfrastructureEnvironmentPostProcessor</c>. It lets every payments test that starts the
/// whole application (<c>PaymentsServiceApplication.Build</c>) run with no database or Kafka settings of its own: it
/// starts the shared containers and provides <c>DATABASE_URL</c> (as <c>payments_user</c>) and
/// <c>KAFKA_BOOTSTRAP_SERVERS</c>, applies the real payments migrations, and makes the relay, the sweeper and the
/// refund worker idle in effect (an hour between runs). It acts only when the application is payments-service: the
/// system test runs loan-service in the same process and gives it its own settings. Command-line arguments rank above this.
/// </summary>
public sealed class TestInfrastructureStartup : IHostingStartup
{
    private const string AssembliesVariable = "ASPNETCORE_HOSTINGSTARTUPASSEMBLIES";
    private const string PaymentsApplication = "PaymentsService.Bootstrap";

    [ModuleInitializer]
    internal static void Register() =>
        Environment.SetEnvironmentVariable(AssembliesVariable, typeof(TestInfrastructureStartup).Assembly.GetName().Name);

    public void Configure(IWebHostBuilder builder) =>
        builder.ConfigureAppConfiguration((context, configuration) =>
        {
            if (context.HostingEnvironment.ApplicationName != PaymentsApplication)
            {
                return;
            }

            var source = new MemoryConfigurationSource
            {
                InitialData = new Dictionary<string, string?>
                {
                    ["DATABASE_URL"] = TestInfrastructure.PaymentsDatabaseUrl(),
                    ["KAFKA_BOOTSTRAP_SERVERS"] = TestInfrastructure.KafkaBootstrapServers(),
                    ["Payments:Migrations:Enabled"] = "true",
                    ["Payments:Migrations:Location"] = TestInfrastructure.Migrations("payments"),
                    ["Payments:Outbox:Relay:InitialDelay"] = "01:00:00",
                    ["Payments:Outbox:Relay:Interval"] = "01:00:00",
                    ["Payments:Outbox:Janitor:InitialDelay"] = "01:00:00",
                    ["Payments:Saga:SweepInitialDelay"] = "01:00:00",
                    ["Payments:Saga:SweepInterval"] = "01:00:00",
                    ["Payments:Refunds:InitialDelay"] = "01:00:00",
                    ["Payments:Refunds:Interval"] = "01:00:00",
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
