using LoanServicing.Loans.Adapter.Persistence;
using LoanServicing.Loans.Domain.Event;
using LoanServicing.Loans.Domain.Model;

namespace LoanServicing.Loans.Adapter.Persistence.Tests;

/// <summary>Fixed UTC clock.</summary>
public sealed class FixedClock(DateTimeOffset now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => now;
}

internal static class PersistenceFixtures
{
    public static readonly Currency Eur = Currency.GetInstance("EUR");

    /// <summary>A serializer that needs no messaging adapter: the type is the event class, the payload its loan id.</summary>
    public static IOutboxEventSerializer Serializer() => new TestSerializer();

    public static Loan DraftLoan() =>
        Loan.Originate(LoanId.NewId(), new BorrowerId(Guid.NewGuid()), new Money(1000.50m, Eur),
            new InterestRate(6.5m), new Term(12), new DateOnly(2030, 1, 1));

    private sealed class TestSerializer : IOutboxEventSerializer
    {
        public IOutboxEventSerializer.Serialized Serialize(LoanEvent loanEvent) =>
            new("loan." + loanEvent.GetType().Name + ".v1", "{\"loanId\":\"" + loanEvent.LoanId + "\"}", "{}");
    }

    public sealed class FailingSerializer : IOutboxEventSerializer
    {
        public IOutboxEventSerializer.Serialized Serialize(LoanEvent loanEvent) =>
            throw new InvalidOperationException("serializer down");
    }
}
