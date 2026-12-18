using LoanServicing.PaymentsService.Adapter.Messaging;
using LoanServicing.PaymentsService.Adapter.Persistence;
using LoanServicing.PaymentsService.Application.Port.In;
using LoanServicing.PaymentsService.Application.Port.Out;
using LoanServicing.PaymentsService.Application.Service;
using LoanServicing.PaymentsService.Domain.Saga;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace LoanServicing.PaymentsService.Bootstrap;

/// <summary>
/// Wires the use cases to the persistence adapter. Each use case is one transaction, so a saga change, its outbox rows,
/// its refund request and its inbox row commit or roll back together (ADR-0020, ADR-0024).
/// </summary>
public static class PaymentsServiceConfiguration
{
    public static IServiceCollection AddPaymentsService(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        services.AddSingleton<TimeProvider>(new UtcTimeProvider());
        // The connection string is read on first use, after every configuration source has been added.
        services.AddSingleton(sp => new PaymentsDatabase(DatabaseUrl.ConnectionString(sp.GetRequiredService<IConfiguration>())));
        services.AddSingleton<IPaymentRepository, JdbcPaymentRepository>();
        services.AddSingleton<ISagaRepository, JdbcSagaRepository>();
        services.AddSingleton<IRefundRequests, JdbcRefundRequests>();
        services.AddSingleton<IInbox, JdbcInbox>();
        services.AddSingleton<ILoanViews, JdbcLoanViews>();
        services.AddSingleton<IIdempotencyStore, JdbcIdempotencyStore>();
        services.AddSingleton<IPaymentMessages, PaymentOutboxWriter>();
        services.AddSingleton<JdbcOutbox>();
        // The relay lives in the messaging adapter and the SQL in the persistence adapter; this joins them.
        services.AddSingleton<IOutbox, JdbcOutboxBridge>();
        services.AddSingleton<ITransactionOperations, PaymentsDatabaseTransactions>();
        // ADR-0023: wait 5 minutes for a reply, resend at most 3 times. The system test shortens the timeout.
        services.AddSingleton(sp =>
        {
            var section = sp.GetRequiredService<IConfiguration>().GetSection("Payments:Saga");
            return new SagaPolicy(
                section.GetValue<TimeSpan?>("Timeout") ?? TimeSpan.FromMinutes(5),
                section.GetValue<int?>("MaxResends") ?? 3);
        });
        services.AddSingleton<IRefundGateway, LoggingRefundGateway>();
        services.AddSingleton<ISagaAlerts, MeterSagaAlerts>();

        services.AddSingleton(sp =>
        {
            var payments = sp.GetRequiredService<IPaymentRepository>();
            var sagas = sp.GetRequiredService<ISagaRepository>();
            var messages = sp.GetRequiredService<IPaymentMessages>();
            var refunds = sp.GetRequiredService<IRefundRequests>();
            var alerts = sp.GetRequiredService<ISagaAlerts>();
            var clock = sp.GetRequiredService<TimeProvider>();
            var policy = sp.GetRequiredService<SagaPolicy>();
            var loggers = sp.GetRequiredService<ILoggerFactory>();
            return new TransactionalUseCases(
                sp.GetRequiredService<PaymentsDatabase>(),
                new ReceivePaymentService(payments, sagas, messages, refunds, alerts, clock, policy),
                new GetPaymentService(payments, sagas),
                new HandleLoanReplyService(
                    sp.GetRequiredService<IInbox>(), payments, sagas, messages, refunds, alerts, clock, policy,
                    loggers.CreateLogger<HandleLoanReplyService>()),
                new TrackLoanService(sp.GetRequiredService<IInbox>(), sp.GetRequiredService<ILoanViews>()),
                new SweepTimedOutSagasService(payments, sagas, messages, refunds, alerts, clock, policy),
                new IssueRequestedRefundsService(
                    refunds, sp.GetRequiredService<IRefundGateway>(), payments, sagas, messages, alerts, clock, policy,
                    loggers.CreateLogger<IssueRequestedRefundsService>()));
        });
        services.AddSingleton<IReceivePayment>(sp => sp.GetRequiredService<TransactionalUseCases>());
        services.AddSingleton<IGetPayment>(sp => sp.GetRequiredService<TransactionalUseCases>());
        services.AddSingleton<IHandleLoanReply>(sp => sp.GetRequiredService<TransactionalUseCases>());
        services.AddSingleton<ITrackLoan>(sp => sp.GetRequiredService<TransactionalUseCases>());
        services.AddSingleton<ISweepTimedOutSagas>(sp => sp.GetRequiredService<TransactionalUseCases>());
        services.AddSingleton<IIssueRequestedRefunds>(sp => sp.GetRequiredService<TransactionalUseCases>());
        return services;
    }

    private sealed class UtcTimeProvider : TimeProvider
    {
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }

    /// <summary>Maps the persistence adapter's rows to the messaging adapter's messages.</summary>
    private sealed class JdbcOutboxBridge(JdbcOutbox jdbc) : IOutbox
    {
        public IReadOnlyList<IOutbox.Message> LockBatch(int limit) =>
            jdbc.LockBatch(limit)
                .Select(r => new IOutbox.Message(
                    r.Id, r.AggregateType, r.AggregateId, r.EventType, r.Payload, r.OccurredAt, r.Topic, r.Key))
                .ToList();

        public void MarkPublished(Guid id) => jdbc.MarkPublished(id);

        public void RecordFailure(Guid id) => jdbc.RecordFailure(id);

        public int DeletePublishedBefore(DateTimeOffset cutoff) => jdbc.DeletePublishedBefore(cutoff);
    }

    private sealed class PaymentsDatabaseTransactions(PaymentsDatabase db) : ITransactionOperations
    {
        public T Execute<T>(Func<T> action) => db.InTransaction(action);
    }
}
