using LoanServicing.LoanService.Adapter.Messaging;
using LoanServicing.LoanService.Adapter.Persistence;
using LoanServicing.LoanService.Application.Port.In;
using LoanServicing.LoanService.Application.Port.Out;
using LoanServicing.LoanService.Application.Service;
using LoanServicing.LoanService.Domain.Model;
using LoanServicing.LoanService.Domain.Service;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace LoanServicing.LoanService.Bootstrap;

/// <summary>
/// Wires the use cases to the persistence adapter. Each command use case is one transaction (ADR-0011): the
/// repository save and the outbox insert commit or roll back together (ADR-0020).
/// </summary>
public static class LoanServiceConfiguration
{
    public static IServiceCollection AddLoanService(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        // Stands in for Clock.systemUTC(); the services read GetLocalNow().
        services.AddSingleton<TimeProvider>(new UtcTimeProvider());
        // The connection string is read on first use, after every configuration source has been added.
        services.AddSingleton(sp => new LoanDatabase(DatabaseUrl.ConnectionString(sp.GetRequiredService<IConfiguration>())));
        services.AddSingleton<JdbcLoanRepository>();
        services.AddSingleton<ILoanRepository>(sp => sp.GetRequiredService<JdbcLoanRepository>());
        services.AddSingleton<OutboxWriter>();
        services.AddSingleton<ILoanEventPublisher>(sp => sp.GetRequiredService<OutboxWriter>());
        services.AddSingleton<IReplyOutbox, ReplyOutboxBridge>();
        services.AddSingleton<JdbcInbox>();
        services.AddSingleton<IInbox, InboxBridge>();
        services.AddSingleton<IIdempotencyStore, JdbcIdempotencyStore>();
        services.AddSingleton<JdbcOutbox>();
        // No rate source exists, so a currency mismatch stays a mismatch (422).
        services.AddSingleton<IExchangeRates, NoExchangeRates>();
        services.AddSingleton(DelinquencyPolicy.Standard());
        // The relay lives in the messaging adapter and the SQL in the persistence adapter; this joins them.
        services.AddSingleton<IOutbox, JdbcOutboxBridge>();
        services.AddSingleton<ITransactionOperations, LoanDatabaseTransactions>();

        services.AddSingleton(sp =>
        {
            var repository = sp.GetRequiredService<ILoanRepository>();
            var publisher = sp.GetRequiredService<ILoanEventPublisher>();
            var clock = sp.GetRequiredService<TimeProvider>();
            return new TransactionalUseCases(
                sp.GetRequiredService<LoanDatabase>(),
                new OriginateLoanService(repository, publisher),
                new GetLoanService(repository),
                new ActivateLoanService(repository, publisher, clock),
                new ApplyPaymentService(repository, publisher, sp.GetRequiredService<IExchangeRates>()),
                new CloseLoanService(repository, publisher, clock),
                new EvaluateDelinquencyService(repository, publisher, clock, sp.GetRequiredService<DelinquencyPolicy>()));
        });
        services.AddSingleton<IOriginateLoan>(sp => sp.GetRequiredService<TransactionalUseCases>());
        services.AddSingleton<IGetLoan>(sp => sp.GetRequiredService<TransactionalUseCases>());
        services.AddSingleton<IActivateLoan>(sp => sp.GetRequiredService<TransactionalUseCases>());
        services.AddSingleton<IApplyPayment>(sp => sp.GetRequiredService<TransactionalUseCases>());
        services.AddSingleton<ICloseLoan>(sp => sp.GetRequiredService<TransactionalUseCases>());
        services.AddSingleton<IEvaluateDelinquency>(sp => sp.GetRequiredService<TransactionalUseCases>());
        return services;
    }

    private sealed class UtcTimeProvider : TimeProvider
    {
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }

    private sealed class NoExchangeRates : IExchangeRates
    {
        public decimal? Rate(Currency from, Currency to) => null;
    }

    /// <summary>Maps the persistence adapter's rows to the messaging adapter's messages.</summary>
    private sealed class JdbcOutboxBridge(JdbcOutbox jdbc) : IOutbox
    {
        public IReadOnlyList<IOutbox.Message> LockBatch(int limit) =>
            jdbc.LockBatch(limit)
                .Select(r => new IOutbox.Message(r.Id, r.AggregateType, r.AggregateId, r.EventType, r.Payload, r.OccurredAt, r.Topic))
                .ToList();

        public void MarkPublished(Guid id) => jdbc.MarkPublished(id);

        public void RecordFailure(Guid id) => jdbc.RecordFailure(id);

        public int DeletePublishedBefore(DateTimeOffset cutoff) => jdbc.DeletePublishedBefore(cutoff);
    }

    private sealed class InboxBridge(JdbcInbox jdbc) : IInbox
    {
        public bool FirstDelivery(Guid messageId) => jdbc.FirstDelivery(messageId);
    }

    private sealed class ReplyOutboxBridge(OutboxWriter writer) : IReplyOutbox
    {
        public void Append(Guid loanId, string type, string dataJson) => writer.AppendReply(loanId, type, dataJson);
    }

    private sealed class LoanDatabaseTransactions(LoanDatabase db) : ITransactionOperations
    {
        public T Execute<T>(Func<T> action) => db.InTransaction(action);
    }
}
