using LoanServicing.Loans.Adapter.Web.Idempotency;
using LoanServicing.Loans.Application.Port.In;
using LoanServicing.Loans.Application.Port.Out;
using LoanServicing.Loans.Application.Service;
using LoanServicing.Loans.Domain.Service;
using LoanServicing.Loans.Host.Adapter;

namespace LoanServicing.Loans.Host;

public static class UseCaseRegistration
{
    /// <summary>Wires the use-case services and the in-memory adapters that stand in until P5.</summary>
    public static IServiceCollection AddLoanUseCases(this IServiceCollection services)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(DelinquencyPolicy.Standard);
        services.AddSingleton<ILoanRepository, InMemoryLoanRepository>();
        services.AddSingleton<ILoanEventPublisher, LoggingLoanEventPublisher>();
        services.AddSingleton<IExchangeRates, RejectingExchangeRates>();
        services.AddSingleton<IIdempotencyStore, InMemoryIdempotencyStore>();
        services.AddSingleton<IOriginateLoan, OriginateLoanService>();
        services.AddSingleton<IGetLoan, GetLoanService>();
        services.AddSingleton<IActivateLoan, ActivateLoanService>();
        services.AddSingleton<IApplyPayment, ApplyPaymentService>();
        services.AddSingleton<ICloseLoan, CloseLoanService>();
        services.AddSingleton<IEvaluateDelinquency, EvaluateDelinquencyService>();
        return services;
    }
}
