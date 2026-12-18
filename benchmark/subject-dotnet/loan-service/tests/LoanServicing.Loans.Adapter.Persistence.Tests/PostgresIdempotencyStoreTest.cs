using FluentAssertions;

namespace LoanServicing.Loans.Adapter.Persistence.Tests;

[Collection(PostgresCollection.Name)]
public sealed class PostgresIdempotencyStoreTest
{
    private static readonly DateTimeOffset T0 = new(2030, 1, 1, 10, 0, 0, TimeSpan.Zero);

    private readonly PostgresFixture _pg;

    public PostgresIdempotencyStoreTest(PostgresFixture pg)
    {
        _pg = pg;
        pg.EmptyTables();
    }

    private PostgresIdempotencyStore StoreAt(DateTimeOffset now) => new(_pg.Db, new FixedClock(now));

    [Fact]
    public void SavesAndFindsAnEntry()
    {
        StoreAt(T0).Save("k1", new PostgresIdempotencyStore.Stored("hash", 201, "{\"id\":\"x\"}"));

        var found = StoreAt(T0.AddHours(1)).Find("k1");

        found.Should().NotBeNull();
        found!.RequestHash.Should().Be("hash");
        found.ResponseStatus.Should().Be(201);
        found.ResponseBodyJson.Should().Contain("\"id\"");
        StoreAt(T0).Find("other").Should().BeNull();
    }

    [Fact]
    public void AnEntryExpiresAfter24Hours()
    {
        StoreAt(T0).Save("k1", new PostgresIdempotencyStore.Stored("hash", 200, null));

        StoreAt(T0.AddHours(23)).Find("k1").Should().NotBeNull();
        StoreAt(T0.AddHours(24).AddSeconds(1)).Find("k1").Should().BeNull();
    }

    [Fact]
    public void AnExpiredKeyCanBeReused()
    {
        StoreAt(T0).Save("k1", new PostgresIdempotencyStore.Stored("old", 200, null));
        var later = T0.AddHours(25);

        StoreAt(later).Save("k1", new PostgresIdempotencyStore.Stored("new", 201, "{}"));

        var found = StoreAt(later).Find("k1");
        found!.RequestHash.Should().Be("new");
        found.ResponseStatus.Should().Be(201);
    }

    [Fact]
    public void ALiveKeyCannotBeOverwritten()
    {
        StoreAt(T0).Save("k1", new PostgresIdempotencyStore.Stored("first", 200, null));

        var save = () => StoreAt(T0.AddSeconds(5)).Save("k1", new PostgresIdempotencyStore.Stored("second", 200, null));

        save.Should().Throw<InvalidOperationException>();
        StoreAt(T0.AddSeconds(5)).Find("k1")!.RequestHash.Should().Be("first");
    }
}
