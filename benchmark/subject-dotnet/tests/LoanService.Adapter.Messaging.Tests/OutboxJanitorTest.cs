using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;

namespace LoanServicing.LoanService.Adapter.Messaging.Tests;

public class OutboxJanitorTest
{
    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class FailingOutbox : FakeOutbox
    {
        public override int DeletePublishedBefore(DateTimeOffset cutoff) => throw new InvalidOperationException("db down");
    }

    [Fact]
    public void deletes_published_rows_older_than_seven_days()
    {
        var outbox = new FakeOutbox { DeleteResult = 4 };
        var now = DateTimeOffset.Parse("2026-03-10T12:00:00Z", System.Globalization.CultureInfo.InvariantCulture);
        var janitor = new OutboxJanitor(outbox, new FixedTime(now), NullLogger<OutboxJanitor>.Instance);

        var deleted = janitor.Clean();

        deleted.Should().Be(4);
        outbox.DeletedBefore.Should().Be(DateTimeOffset.Parse("2026-03-03T12:00:00Z", System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public void a_failure_in_the_scheduled_run_does_not_escape()
    {
        var janitor = new OutboxJanitor(new FailingOutbox(), TimeProvider.System, NullLogger<OutboxJanitor>.Instance);

        var act = janitor.ScheduledClean;

        act.Should().NotThrow();
    }
}
