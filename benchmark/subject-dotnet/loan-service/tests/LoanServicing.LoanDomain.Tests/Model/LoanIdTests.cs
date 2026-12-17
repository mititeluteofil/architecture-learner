using FluentAssertions;
using LoanServicing.LoanDomain.Model;

namespace LoanServicing.LoanDomain.Tests.Model;

public class LoanIdTests
{
    [Fact]
    public void rejects_null()
    {
        // Guid cannot be null; the default value is the closest case and must be refused too.
        Action act = () => _ = new LoanId(default);
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void rejects_non_v7()
    {
        Action random = () => _ = new LoanId(Guid.NewGuid());
        Action empty = () => _ = new LoanId(Guid.Empty);
        random.Should().Throw<ArgumentException>().WithMessage("LoanId must be a UUID v7 but was v4");
        empty.Should().Throw<ArgumentException>().WithMessage("LoanId must be a UUID v7 but was v0");
    }

    [Fact]
    public void new_id_produces_distinct_v7_ids()
    {
        var ids = new HashSet<LoanId>();
        for (int i = 0; i < 1000; i++)
        {
            LoanId id = LoanId.NewId();
            id.Value.Version.Should().Be(7);
            id.Value.ToString()[19].Should().BeOneOf('8', '9', 'a', 'b'); // RFC 4122 variant (binary 10)
            ids.Add(id);
        }

        ids.Should().HaveCount(1000);
    }

    [Fact]
    public void new_id_is_time_ordered()
    {
        LoanId first = LoanId.NewId();
        Thread.Sleep(5);
        LoanId second = LoanId.NewId();
        Millis(second).Should().BeGreaterThan(Millis(first));
    }

    [Fact]
    public void equality_by_uuid()
    {
        Guid uuid = LoanId.NewId().Value;
        new LoanId(uuid).Should().Be(new LoanId(uuid));
        new LoanId(uuid).GetHashCode().Should().Be(new LoanId(uuid).GetHashCode());
        LoanId.NewId().Should().NotBe(LoanId.NewId());
    }

    [Fact]
    public void to_string_is_uuid_string()
    {
        LoanId id = LoanId.NewId();
        id.ToString().Should().Be(id.Value.ToString());
    }

    private static long Millis(LoanId id)
    {
        byte[] bytes = id.Value.ToByteArray(bigEndian: true);
        long millis = 0;
        for (int i = 0; i < 6; i++)
        {
            millis = (millis << 8) | bytes[i];
        }

        return millis;
    }
}
