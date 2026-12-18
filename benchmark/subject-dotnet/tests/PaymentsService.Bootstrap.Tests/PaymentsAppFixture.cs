using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

namespace LoanServicing.PaymentsService.Bootstrap.Tests;

/// <summary>
/// The whole payments-service on a free port, set up by <see cref="TestInfrastructureStartup"/> (real Postgres and Kafka,
/// relay, sweeper and refund worker idle). Counterpart of Java's <c>@SpringBootTest</c> of the contract tests.
/// </summary>
public sealed class PaymentsAppFixture : IAsyncLifetime
{
    internal WebApplication App { get; private set; } = null!;

    internal T Service<T>() where T : notnull => App.Services.GetRequiredService<T>();

    public async Task InitializeAsync()
    {
        App = PaymentsServiceApplication.Build(["--PORT=0"]);
        await App.StartAsync();
    }

    public async Task DisposeAsync()
    {
        await App.StopAsync();
        await App.DisposeAsync();
    }
}
