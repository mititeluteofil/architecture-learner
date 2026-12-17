using LoanServicing.LoanAdapterWeb;
using LoanServicing.LoanApplication.Port.In;
using LoanServicing.LoanApplication.Port.Out;
using LoanServicing.LoanApplication.Service;
using LoanServicing.LoanBootstrap.Memory;
using LoanServicing.LoanDomain.Service;

namespace LoanServicing.LoanBootstrap;

/// <summary>Wires the framework-free use-case services and, until P5, the in-memory adapters.</summary>
public static class UseCaseConfiguration
{
    /// <summary>ADR-0015: keys expire after 24 hours.</summary>
    internal static readonly TimeSpan IdempotencyTtl = TimeSpan.FromHours(24);

    public static IServiceCollection AddLoanUseCases(this IServiceCollection services)
    {
        services.AddLoanWebAdapter();
        services.AddSingleton<TimeProvider, UtcClock>();
        services.AddSingleton(DelinquencyPolicy.Standard());
        services.AddSingleton<ILoanRepository, InMemoryLoanRepository>();
        services.AddSingleton<ILoanEventPublisher, LoggingEventPublisher>();
        services.AddSingleton<IExchangeRates, NoExchangeRates>();
        services.AddSingleton<IIdempotencyStore>(provider => new InMemoryIdempotencyStore(provider.GetRequiredService<TimeProvider>(), IdempotencyTtl));
        services.AddSingleton<IOriginateLoan>(p => new OriginateLoanService(
            p.GetRequiredService<ILoanRepository>(), p.GetRequiredService<ILoanEventPublisher>()));
        services.AddSingleton<IGetLoan>(p => new GetLoanService(p.GetRequiredService<ILoanRepository>()));
        services.AddSingleton<IActivateLoan>(p => new ActivateLoanService(
            p.GetRequiredService<ILoanRepository>(), p.GetRequiredService<ILoanEventPublisher>(), p.GetRequiredService<TimeProvider>()));
        services.AddSingleton<ICloseLoan>(p => new CloseLoanService(
            p.GetRequiredService<ILoanRepository>(), p.GetRequiredService<ILoanEventPublisher>(), p.GetRequiredService<TimeProvider>()));
        services.AddSingleton<IApplyPayment>(p => new ApplyPaymentService(
            p.GetRequiredService<ILoanRepository>(), p.GetRequiredService<ILoanEventPublisher>(),
            p.GetRequiredService<IExchangeRates>(), p.GetRequiredService<TimeProvider>()));
        services.AddSingleton<IEvaluateDelinquency>(p => new EvaluateDelinquencyService(
            p.GetRequiredService<ILoanRepository>(), p.GetRequiredService<ILoanEventPublisher>(),
            p.GetRequiredService<TimeProvider>(), p.GetRequiredService<DelinquencyPolicy>()));
        return services;
    }
}
