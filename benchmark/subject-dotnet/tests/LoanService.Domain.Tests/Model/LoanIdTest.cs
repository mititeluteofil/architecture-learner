using FluentAssertions;
using LoanServicing.LoanService.Domain.Model;

namespace LoanServicing.LoanService.Domain.Tests.Model;

public class LoanIdTest
{
    [Fact]
    public void loan_id_cannot_be_created_from_a_null_uuid()
    {
        // Guid is a value type and cannot be null; the default (empty) Guid is rejected instead.
        typeof(Guid).IsValueType.Should().BeTrue();
        typeof(LoanId).GetProperty(nameof(LoanId.Value))!.PropertyType.Should().Be(typeof(Guid));
        var act = () => new LoanId(default);
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void loan_id_rejects_uuid_versions_other_than_7()
    {
        var random = () => new LoanId(Guid.NewGuid());
        random.Should().Throw<ArgumentException>();
        var empty = () => new LoanId(Guid.Empty);
        empty.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void new_id_produces_distinct_ids()
    {
        var ids = new HashSet<LoanId>();
        for (var i = 0; i < 1000; i++)
        {
            ids.Add(LoanId.NewId());
        }

        ids.Should().HaveCount(1000);
    }

    [Fact]
    public void new_id_produces_time_ordered_version_7_uuids()
    {
        var ids = new List<LoanId>();
        for (var i = 0; i < 3; i++)
        {
            ids.Add(LoanId.NewId());
            Thread.Sleep(2);
        }

        foreach (var id in ids)
        {
            id.Value.Version.Should().Be(7);
            (id.Value.Variant & 0xC).Should().Be(0x8); // RFC 4122 variant (Java variant() == 2)
        }

        for (var i = 1; i < ids.Count; i++)
        {
            Timestamp(ids[i]).Should().BeGreaterThan(Timestamp(ids[i - 1]));
        }
    }

    [Fact]
    public void loan_ids_wrapping_the_same_uuid_are_equal_with_the_same_hash_code()
    {
        var uuid = LoanId.NewId().Value;
        new LoanId(uuid).Should().Be(new LoanId(uuid));
        new LoanId(uuid).GetHashCode().Should().Be(new LoanId(uuid).GetHashCode());
    }

    [Fact]
    public void loan_ids_wrapping_different_uuids_are_not_equal()
    {
        LoanId.NewId().Should().NotBe(LoanId.NewId());
    }

    [Fact]
    public void to_string_exposes_the_canonical_uuid_string()
    {
        var id = LoanId.NewId();
        id.ToString().Should().Be(id.Value.ToString());
    }

    private static long Timestamp(LoanId id)
    {
        var bytes = id.Value.ToByteArray(bigEndian: true);
        long ms = 0;
        for (var i = 0; i < 6; i++)
        {
            ms = (ms << 8) | bytes[i];
        }

        return ms;
    }
}
