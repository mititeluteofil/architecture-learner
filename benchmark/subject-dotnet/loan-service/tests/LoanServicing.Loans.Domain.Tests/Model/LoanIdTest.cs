using FluentAssertions;
using LoanServicing.Loans.Domain.Model;

namespace LoanServicing.Loans.Domain.Tests.Model;

public class LoanIdTest
{
    [Fact(DisplayName = "loan id cannot be created from a null uuid")]
    public void Null_uuid_rejected()
    {
        // Guid is a value type: the closest equivalent of a null uuid is the empty/default Guid.
        var empty = () => new LoanId(Guid.Empty);
        var dflt = () => new LoanId(default);
        empty.Should().Throw<ArgumentException>();
        dflt.Should().Throw<ArgumentException>();
    }

    [Fact(DisplayName = "loan id rejects uuid versions other than 7")]
    public void Non_v7_rejected()
    {
        var random = () => new LoanId(Guid.NewGuid());
        var zero = () => new LoanId(Guid.Empty);
        random.Should().Throw<ArgumentException>();
        zero.Should().Throw<ArgumentException>();
    }

    [Fact(DisplayName = "newId produces distinct version 7 ids")]
    public void New_id_distinct_v7()
    {
        var ids = new HashSet<LoanId>();
        for (var i = 0; i < 100; i++)
        {
            var id = LoanId.NewId();
            id.Value.Version.Should().Be(7);
            (id.Value.Variant & 0xC).Should().Be(0x8); // RFC 4122 variant, Java variant() == 2
            ids.Add(id);
        }

        ids.Should().HaveCount(100);
    }

    [Fact(DisplayName = "newId ids carry a non-decreasing millisecond timestamp prefix")]
    public void Time_ordered()
    {
        var prefixes = new List<long>();
        for (var i = 0; i < 3; i++)
        {
            var bytes = LoanId.NewId().Value.ToByteArray(bigEndian: true);
            long prefix = 0;
            for (var b = 0; b < 6; b++)
            {
                prefix = (prefix << 8) | bytes[b];
            }

            prefixes.Add(prefix);
            Thread.Sleep(2);
        }

        prefixes.Should().BeInAscendingOrder();
        prefixes[0].Should().BeLessThan(prefixes[2]);
    }

    [Fact(DisplayName = "loan ids wrapping the same uuid are equal; different uuids are not")]
    public void Equality()
    {
        var uuid = LoanId.NewId().Value;
        new LoanId(uuid).Should().Be(new LoanId(uuid));
        new LoanId(uuid).GetHashCode().Should().Be(new LoanId(uuid).GetHashCode());
        LoanId.NewId().Should().NotBe(LoanId.NewId());
    }

    [Fact(DisplayName = "toString exposes the canonical uuid string")]
    public void To_string()
    {
        var id = LoanId.NewId();
        id.ToString().Should().Be(id.Value.ToString());
    }
}
