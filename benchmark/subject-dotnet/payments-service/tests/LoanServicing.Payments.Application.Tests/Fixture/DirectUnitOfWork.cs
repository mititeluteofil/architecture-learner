using LoanServicing.Payments.Application.Port.Out;

namespace LoanServicing.Payments.Application.Tests.Fixture;

/// <summary>A transaction over InMemoryStore: on an exception everything the work changed is put back.</summary>
public sealed class DirectUnitOfWork(InMemoryStore store) : IUnitOfWork
{
    public T InTransaction<T>(Func<T> work)
    {
        var payments = store.Payments.ToList();
        var sagas = store.Sagas.ToList();
        var refunds = store.Refunds.ToList();
        try
        {
            return work();
        }
        catch (Exception)
        {
            Restore(store.Payments, payments);
            Restore(store.Sagas, sagas);
            Restore(store.Refunds, refunds);
            throw;
        }
    }

    private static void Restore<TKey, TValue>(Dictionary<TKey, TValue> target, List<KeyValuePair<TKey, TValue>> saved)
        where TKey : notnull
    {
        target.Clear();
        foreach (var (key, value) in saved)
        {
            target[key] = value;
        }
    }
}
