using LoanServicing.LoanAdapterMessaging;
using LoanServicing.LoanAdapterPersistence;
using LoanServicing.LoanAdapterWeb;
using LoanServicing.LoanApplication.Port.In;
using LoanServicing.LoanApplication.Port.Out;
using LoanServicing.LoanApplication.Service;
using LoanServicing.LoanBootstrap.Memory;
using LoanServicing.LoanDomain.Model;
using LoanServicing.LoanDomain.Service;

namespace LoanServicing.LoanBootstrap;

/// <summary>
/// Wires the framework-free use-case services to the adapters. Each use case runs inside <see cref="TransactionBoundary"/>,
/// so saving the loan and writing its events to the outbox are one transaction (ADR-0020).
/// </summary>
public static class UseCaseConfiguration
{
    public static IServiceCollection AddLoanUseCases(this IServiceCollection services)
    {
        services.AddLoanWebAdapter();
        services.AddLoanPersistenceAdapter(
            provider => DatabaseUrl.ConnectionString(provider.GetRequiredService<IConfiguration>()),
            provider => LoanSettings.IdempotencyTimeToLive(provider.GetRequiredService<IConfiguration>()));
        services.AddLoanMessagingAdapter(provider => LoanSettings.Messaging(provider.GetRequiredService<IConfiguration>()));
        services.AddHostedService<DatabaseMigrations>();
        services.AddSingleton<TransactionBoundary>();
        services.AddSingleton<TimeProvider, UtcClock>();
        services.AddSingleton(DelinquencyPolicy.Standard());
        services.AddSingleton<IExchangeRates, NoExchangeRates>();
        services.AddSingleton<IOriginateLoan>(p => new Originate(p.GetRequiredService<TransactionBoundary>(), new OriginateLoanService(
            p.GetRequiredService<ILoanRepository>(), p.GetRequiredService<ILoanEventPublisher>())));
        services.AddSingleton<IGetLoan>(p => new Get(p.GetRequiredService<TransactionBoundary>(), new GetLoanService(
            p.GetRequiredService<ILoanRepository>())));
        services.AddSingleton<IActivateLoan>(p => new Activate(p.GetRequiredService<TransactionBoundary>(), new ActivateLoanService(
            p.GetRequiredService<ILoanRepository>(), p.GetRequiredService<ILoanEventPublisher>(), p.GetRequiredService<TimeProvider>())));
        services.AddSingleton<ICloseLoan>(p => new Close(p.GetRequiredService<TransactionBoundary>(), new CloseLoanService(
            p.GetRequiredService<ILoanRepository>(), p.GetRequiredService<ILoanEventPublisher>(), p.GetRequiredService<TimeProvider>())));
        services.AddSingleton<IApplyPayment>(p => new Apply(p.GetRequiredService<TransactionBoundary>(), new ApplyPaymentService(
            p.GetRequiredService<ILoanRepository>(), p.GetRequiredService<ILoanEventPublisher>(),
            p.GetRequiredService<IExchangeRates>(), p.GetRequiredService<TimeProvider>())));
        // One transaction for inbox, loan, events and reply, around the plain service: if IApplyPayment were its own
        // transactional wrapper here, a refused payment would still be a rollback of the shared work (ADR-0024).
        services.AddSingleton<IHandleApplyPaymentCommand>(p => new HandleApplyPayment(p.GetRequiredService<TransactionBoundary>(),
            new HandleApplyPaymentCommandService(
                p.GetRequiredService<IInbox>(),
                new ApplyPaymentService(p.GetRequiredService<ILoanRepository>(), p.GetRequiredService<ILoanEventPublisher>(),
                    p.GetRequiredService<IExchangeRates>(), p.GetRequiredService<TimeProvider>()),
                p.GetRequiredService<ILoanReplyPublisher>())));
        services.AddSingleton<IEvaluateDelinquency>(p => new Evaluate(p.GetRequiredService<TransactionBoundary>(), new EvaluateDelinquencyService(
            p.GetRequiredService<ILoanRepository>(), p.GetRequiredService<ILoanEventPublisher>(),
            p.GetRequiredService<TimeProvider>(), p.GetRequiredService<DelinquencyPolicy>())));
        return services;
    }

    // Each decorator is `command => tx.Required(() => service.Execute(command))`.
    private sealed class Originate(TransactionBoundary tx, IOriginateLoan service) : IOriginateLoan
    {
        public Loan Execute(IOriginateLoan.Command command) => tx.Required(() => service.Execute(command));
    }

    private sealed class Get(TransactionBoundary tx, IGetLoan service) : IGetLoan
    {
        public Loan Execute(IGetLoan.Command command) => tx.Required(() => service.Execute(command));
    }

    private sealed class Activate(TransactionBoundary tx, IActivateLoan service) : IActivateLoan
    {
        public Loan Execute(IActivateLoan.Command command) => tx.Required(() => service.Execute(command));
    }

    private sealed class Close(TransactionBoundary tx, ICloseLoan service) : ICloseLoan
    {
        public Loan Execute(ICloseLoan.Command command) => tx.Required(() => service.Execute(command));
    }

    private sealed class Apply(TransactionBoundary tx, IApplyPayment service) : IApplyPayment
    {
        public PaymentApplication Execute(IApplyPayment.Command command) => tx.Required(() => service.Execute(command));
    }

    private sealed class HandleApplyPayment(TransactionBoundary tx, IHandleApplyPaymentCommand service) : IHandleApplyPaymentCommand
    {
        public void Handle(IHandleApplyPaymentCommand.Command command) => tx.Required<object?>(() =>
        {
            service.Handle(command);
            return null;
        });
    }

    private sealed class Evaluate(TransactionBoundary tx, IEvaluateDelinquency service) : IEvaluateDelinquency
    {
        public Loan Execute(IEvaluateDelinquency.Command command) => tx.Required(() => service.Execute(command));
    }
}
