namespace LoanServicing.LoanService.Adapter.Messaging.Tests;

/// <summary>In-memory <see cref="IOutbox"/> that records what the relay and the janitor did.</summary>
internal class FakeOutbox : IOutbox
{
    public List<IOutbox.Message> Pending { get; } = [];

    public List<Guid> Published { get; } = [];

    public Dictionary<Guid, int> Failures { get; } = [];

    public DateTimeOffset? DeletedBefore { get; private set; }

    public int DeleteResult { get; set; }

    public Exception? MarkPublishedFails { get; set; }

    public virtual IReadOnlyList<IOutbox.Message> LockBatch(int limit) => Pending.Take(limit).ToList();

    public void MarkPublished(Guid id)
    {
        if (MarkPublishedFails is not null)
        {
            throw MarkPublishedFails;
        }

        Published.Add(id);
    }

    public void RecordFailure(Guid id) => Failures[id] = Failures.GetValueOrDefault(id) + 1;

    public virtual int DeletePublishedBefore(DateTimeOffset cutoff)
    {
        DeletedBefore = cutoff;
        return DeleteResult;
    }

    public static IOutbox.Message Message(Guid aggregate, string type) =>
        new(Guid.NewGuid(), "Loan", aggregate, type, $"{{\"loanId\":\"{aggregate}\"}}",
            DateTimeOffset.Parse("2026-03-01T10:00:00.123456Z", System.Globalization.CultureInfo.InvariantCulture));
}
