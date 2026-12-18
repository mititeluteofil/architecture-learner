using System.Globalization;
using FluentAssertions;
using LoanServicing.LoanApplication.Port.Out;

namespace LoanServicing.LoanAdapterMessaging.Tests;

public class OutboxJanitorTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2024-05-10T12:00:00Z", CultureInfo.InvariantCulture);

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class RecordingStore : IOutboxStore
    {
        internal List<DateTimeOffset> Cutoffs { get; } = [];

        public void RelayBatch(int limit, IOutboxStore.BatchHandler handler)
        {
        }

        public int DeletePublishedBefore(DateTimeOffset cutoff)
        {
            Cutoffs.Add(cutoff);
            return 3;
        }
    }

    private sealed class BrokenStore : IOutboxStore
    {
        public void RelayBatch(int limit, IOutboxStore.BatchHandler handler)
        {
        }

        public int DeletePublishedBefore(DateTimeOffset cutoff) => throw new InvalidOperationException("db down");
    }

    [Fact]
    public void deletes_rows_published_more_than_seven_days_ago()
    {
        var store = new RecordingStore();

        new OutboxJanitor(store, new FixedClock(Now)).Clean();

        store.Cutoffs.Should().Equal(DateTimeOffset.Parse("2024-05-03T12:00:00Z", CultureInfo.InvariantCulture));
    }

    [Fact]
    public void a_failing_store_does_not_escape_the_scheduler()
    {
        FluentActions.Invoking(() => new OutboxJanitor(new BrokenStore(), new FixedClock(Now)).Clean()).Should().NotThrow();
    }
}
