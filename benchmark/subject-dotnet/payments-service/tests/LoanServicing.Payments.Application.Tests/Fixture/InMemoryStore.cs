using LoanServicing.Payments.Application.Port.Out;
using LoanServicing.Payments.Domain.Error;
using LoanServicing.Payments.Domain.Model;
using LoanServicing.Payments.Domain.Saga;

namespace LoanServicing.Payments.Application.Tests.Fixture;

/// <summary>All the repositories in memory, with the optimistic version check the Postgres saga repository has.</summary>
public sealed class InMemoryStore : IPaymentRepository, ISagaRepository, IRefundRepository, ILoanViewRepository
{
    public Dictionary<PaymentId, Payment> Payments { get; } = [];

    public Dictionary<SagaId, PaymentAllocationSaga> Sagas { get; } = [];

    public Dictionary<RefundId, Refund> Refunds { get; } = [];

    public Dictionary<LoanId, LoanView> Views { get; } = [];

    public void Insert(Payment payment)
    {
        if (FindByIdempotencyKey(payment.IdempotencyKey) is not null)
        {
            throw new DuplicateIdempotencyKey(payment.IdempotencyKey);
        }

        Payments[payment.Id] = payment;
    }

    public Payment? FindById(PaymentId id) => Payments.GetValueOrDefault(id);

    public Payment? FindByIdempotencyKey(string key) => Payments.Values.FirstOrDefault(p => p.IdempotencyKey == key);

    public void Insert(PaymentAllocationSaga saga) => Sagas[saga.Id] = saga;

    public void Update(PaymentAllocationSaga saga)
    {
        if (!Sagas.TryGetValue(saga.Id, out var stored) || stored.Version != saga.Version)
        {
            throw new SagaConcurrentModification(saga.Id.ToString(), saga.Version);
        }

        Sagas[saga.Id] = saga.WithVersion(saga.Version + 1);
    }

    public PaymentAllocationSaga? FindById(SagaId id) => Sagas.GetValueOrDefault(id);

    public PaymentAllocationSaga? FindByPaymentId(PaymentId paymentId) =>
        Sagas.Values.FirstOrDefault(s => s.PaymentId == paymentId);

    public IReadOnlyList<SagaId> FindDue(DateTimeOffset now, int limit) =>
        Sagas.Values
            .Where(s => s.State is SagaState.AwaitingLoan && s.Deadline is not null && s.Deadline <= now)
            .OrderBy(s => s.Deadline)
            .Take(limit)
            .Select(s => s.Id)
            .ToList();

    public void InsertIfAbsent(Refund refund) => Refunds.TryAdd(refund.Id, refund);

    public IReadOnlyList<Refund> FindPending(int limit) =>
        Refunds.Values.Where(r => r.Status == RefundStatus.PENDING).Take(limit).ToList();

    public IReadOnlyList<Refund> FindForPayment(PaymentId paymentId) =>
        Refunds.Values.Where(r => r.PaymentId == paymentId).ToList();

    public bool MarkIssued(RefundId id, DateTimeOffset at)
    {
        if (!Refunds.TryGetValue(id, out var refund) || refund.Status != RefundStatus.PENDING)
        {
            return false;
        }

        Refunds[id] = refund with
        {
            Status = RefundStatus.ISSUED,
            Attempts = refund.Attempts + 1,
            LastError = null,
            IssuedAt = at,
        };
        return true;
    }

    public void RecordFailure(RefundId id, string error)
    {
        var refund = Refunds[id];
        Refunds[id] = refund with { Attempts = refund.Attempts + 1, LastError = error };
    }

    public void Upsert(LoanId loanId, string? currency, string state, DateTimeOffset at)
    {
        var old = Views.GetValueOrDefault(loanId);
        if (old is not null && old.UpdatedAt > at)
        {
            return;
        }

        Views[loanId] = new LoanView(loanId, currency ?? old?.Currency, state, at);
    }

    public LoanView? Find(LoanId loanId) => Views.GetValueOrDefault(loanId);
}
