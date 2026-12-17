using LoanServicing.LoanService.Application.Port.In;
using LoanServicing.LoanService.Application.Port.Out;
using LoanServicing.LoanService.Application.Service;
using LoanServicing.LoanService.Application.Testing;
using LoanServicing.LoanService.Domain.Event;
using LoanServicing.LoanService.Domain.Model;
using LoanServicing.LoanService.Domain.Service;
using Microsoft.Extensions.DependencyInjection;

namespace LoanServicing.LoanService.Bootstrap;

/// <summary>Wires the use cases to in-memory adapters (P3's test adapters) until P5 brings persistence.</summary>
public static class LoanServiceConfiguration
{
    public static IServiceCollection AddLoanService(this IServiceCollection services)
    {
        // Stands in for Clock.systemUTC(); the services read GetLocalNow().
        services.AddSingleton<TimeProvider>(new UtcTimeProvider());
        services.AddSingleton<ILoanRepository, InMemoryLoanRepository>();
        // Nothing consumes events yet; P5 adds the outbox.
        services.AddSingleton<ILoanEventPublisher, NoOpEventPublisher>();
        // No rate source exists, so a currency mismatch stays a mismatch (422).
        services.AddSingleton<IExchangeRates, NoExchangeRates>();
        services.AddSingleton(DelinquencyPolicy.Standard());
        services.AddSingleton<IIdempotencyStore, InMemoryIdempotencyStore>();

        services.AddSingleton(sp =>
        {
            var repository = sp.GetRequiredService<ILoanRepository>();
            var publisher = sp.GetRequiredService<ILoanEventPublisher>();
            var clock = sp.GetRequiredService<TimeProvider>();
            return new LockedUseCases(
                new OriginateLoanService(repository, publisher),
                new GetLoanService(repository),
                new ActivateLoanService(repository, publisher, clock),
                new ApplyPaymentService(repository, publisher, sp.GetRequiredService<IExchangeRates>()),
                new CloseLoanService(repository, publisher, clock),
                new EvaluateDelinquencyService(repository, publisher, clock, sp.GetRequiredService<DelinquencyPolicy>()));
        });
        services.AddSingleton<IOriginateLoan>(sp => sp.GetRequiredService<LockedUseCases>());
        services.AddSingleton<IGetLoan>(sp => sp.GetRequiredService<LockedUseCases>());
        services.AddSingleton<IActivateLoan>(sp => sp.GetRequiredService<LockedUseCases>());
        services.AddSingleton<IApplyPayment>(sp => sp.GetRequiredService<LockedUseCases>());
        services.AddSingleton<ICloseLoan>(sp => sp.GetRequiredService<LockedUseCases>());
        services.AddSingleton<IEvaluateDelinquency>(sp => sp.GetRequiredService<LockedUseCases>());
        return services;
    }

    private sealed class UtcTimeProvider : TimeProvider
    {
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }

    private sealed class NoOpEventPublisher : ILoanEventPublisher
    {
        public void Publish(IReadOnlyList<LoanEvent> events)
        {
        }
    }

    private sealed class NoExchangeRates : IExchangeRates
    {
        public decimal? Rate(Currency from, Currency to) => null;
    }
}
