using System.Globalization;
using LoanServicing.PaymentsApplication.Error;
using LoanServicing.PaymentsApplication.Port.Out;
using LoanServicing.PaymentsDomain.Model;
using LoanServicing.PaymentsDomain.Saga;

namespace LoanServicing.PaymentsApplication.Tests.Testing;

/// <summary>In-memory adapters for the use-case tests: no database, no broker.</summary>
public static class Fakes
{
    /// <summary>A clock the test moves forward; its local zone is UTC.</summary>
    public sealed class MutableClock : TimeProvider
    {
        private DateTimeOffset _now = DateTimeOffset.Parse("2030-01-10T10:00:00Z", CultureInfo.InvariantCulture);

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

        public DateTimeOffset Instant => _now;

        public void Advance(TimeSpan duration) => _now += duration;

        public override DateTimeOffset GetUtcNow() => _now;
    }

    public sealed class InMemoryPayments : IPaymentRepository
    {
        public Dictionary<PaymentId, Payment> Rows { get; } = [];

        public Payment? FindById(PaymentId id) => Rows.GetValueOrDefault(id);

        public void Save(Payment payment) => Rows[payment.Id] = payment;
    }

    /// <summary>Checks the version like the table does: an update from a stale copy fails.</summary>
    public sealed class InMemorySagas : ISagaRepository
    {
        public Dictionary<SagaId, Saga> Rows { get; } = [];

        public void Insert(Saga saga) => Rows[saga.Id] = saga;

        public Saga? FindByPaymentId(PaymentId paymentId) => Rows.Values.FirstOrDefault(s => s.PaymentId == paymentId);

        public Saga? LockById(SagaId id) => Rows.GetValueOrDefault(id);

        public void Update(Saga saga)
        {
            if (!Rows.TryGetValue(saga.Id, out Saga? stored) || stored.Version != saga.Version)
            {
                throw new ConcurrentModification(saga.Id);
            }

            Rows[saga.Id] = new Saga(saga.Id, saga.PaymentId, saga.State, saga.Deadline, saga.Version + 1);
        }

        public IReadOnlyList<SagaId> FindDueAwaitingLoan(DateTimeOffset now, int limit) =>
            Due<SagaState.AwaitingLoan>(now);

        public IReadOnlyList<SagaId> FindDueRefunds(DateTimeOffset now, int limit) =>
            Due<SagaState.RefundPending>(now);

        private List<SagaId> Due<T>(DateTimeOffset now)
            where T : SagaState =>
            Rows.Values.Where(s => s.State is T && s.IsDue(now)).Select(s => s.Id).ToList();

        public Saga Only() => Rows.Values.First();
    }

    public sealed class InMemoryRefunds : IRefundRepository
    {
        public Dictionary<PaymentId, Refund> Rows { get; } = [];

        public Refund? FindByPayment(PaymentId paymentId) => Rows.GetValueOrDefault(paymentId);

        public void Save(Refund refund) => Rows[refund.PaymentId] = refund;
    }

    public sealed class RecordingPublisher : IPaymentMessagePublisher
    {
        public List<IPaymentMessagePublisher.PaymentMessage> Messages { get; } = [];

        public void Publish(IPaymentMessagePublisher.PaymentMessage message) => Messages.Add(message);

        public List<T> OfType<T>()
            where T : IPaymentMessagePublisher.PaymentMessage => Messages.OfType<T>().ToList();
    }

    public sealed class InMemoryInbox : IInbox
    {
        public HashSet<Guid> Seen { get; } = [];

        public bool FirstTime(Guid messageId) => Seen.Add(messageId);
    }

    public sealed class InMemoryLoanViews : ILoanViews
    {
        public Dictionary<LoanId, ILoanViews.LoanView> Rows { get; } = [];

        public ILoanViews.LoanView? Find(LoanId loanId) => Rows.GetValueOrDefault(loanId);

        public bool Upsert(LoanId loanId, Currency? currency, string state)
        {
            ILoanViews.LoanView? old = Rows.GetValueOrDefault(loanId);
            Currency? known = currency ?? old?.Currency;
            if (known is null)
            {
                return false;
            }

            Rows[loanId] = new ILoanViews.LoanView(loanId, known, state);
            return true;
        }
    }

    public sealed class RecordingAlerts : ISagaAlerts
    {
        public List<Step> FailedAt { get; } = [];

        public void SagaFailed(SagaId saga, PaymentId payment, Step step, string reason) => FailedAt.Add(step);
    }

    /// <summary>Succeeds unless told to fail; remembers every attempt.</summary>
    public sealed class ScriptedRefundGateway : IRefundGateway
    {
        public int FailuresLeft { get; set; }

        public List<Refund> Attempts { get; } = [];

        public void Refund(Refund refund)
        {
            Attempts.Add(refund);
            if (FailuresLeft > 0)
            {
                FailuresLeft--;
                throw new InvalidOperationException("provider unavailable");
            }
        }
    }

    public sealed class DirectUnitOfWork : IUnitOfWork
    {
        public T InTransaction<T>(Func<T> work) => work();
    }
}
