using FluentAssertions;

namespace LoanServicing.Loans.Adapter.Messaging.Tests;

public sealed class OutboxJanitorTest
{
    private static readonly DateTimeOffset Now = new(2030, 2, 1, 0, 0, 0, TimeSpan.Zero);

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    [Fact]
    public void DeletesOnlyPublishedRowsOlderThanSevenDays()
    {
        var outbox = new InMemoryOutbox();
        var oldPublished = outbox.Add(Guid.NewGuid(), "loan.LoanOriginated.v1", "{}", Now.AddDays(-20));
        oldPublished.PublishedAt = Now.AddDays(-8);
        var recentPublished = outbox.Add(Guid.NewGuid(), "loan.LoanOriginated.v1", "{}", Now.AddDays(-3));
        recentPublished.PublishedAt = Now.AddDays(-6);
        var oldUnpublished = outbox.Add(Guid.NewGuid(), "loan.LoanOriginated.v1", "{}", Now.AddDays(-20));

        var deleted = new OutboxJanitor(outbox, new FixedClock(Now)).Purge();

        deleted.Should().Be(1);
        outbox.Rows.Should().HaveCount(2).And.Contain(recentPublished).And.Contain(oldUnpublished);
        outbox.Rows.Should().NotContain(oldPublished);
    }
}
