using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace LoanServicing.PaymentsAdapterMessaging;

/// <summary>Runs <see cref="OutboxJanitor"/> after an initial delay of one minute, then with a fixed delay between runs.</summary>
public sealed class OutboxJanitorService : BackgroundService
{
    internal static readonly TimeSpan InitialDelay = TimeSpan.FromMinutes(1);

    private readonly IServiceProvider _services;
    private readonly MessagingSettings _settings;

    public OutboxJanitorService(IServiceProvider services, MessagingSettings settings)
    {
        _services = services;
        _settings = settings;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_settings.Enabled)
        {
            return;
        }

        try
        {
            await Task.Delay(InitialDelay, stoppingToken);
            var janitor = _services.GetRequiredService<OutboxJanitor>();
            while (!stoppingToken.IsCancellationRequested)
            {
                janitor.Clean();
                await Task.Delay(_settings.JanitorInterval, stoppingToken);
            }
        }
        catch (OperationCanceledException)
        {
            // Stopping.
        }
    }
}
