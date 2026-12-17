using FluentAssertions;
using LoanServicing.LoanService.Domain.Model;

namespace LoanServicing.LoanService.Domain.Tests.Model;

public class BorrowerIdTest
{
    [Fact]
    public void null_is_rejected()
    {
        // Guid is a value type: a null UUID cannot be expressed.
        typeof(BorrowerId).GetProperty(nameof(BorrowerId.Value))!.PropertyType.Should().Be(typeof(Guid));
        typeof(Guid).IsValueType.Should().BeTrue();
    }

    [Fact]
    public void equality_is_by_value()
    {
        var uuid = Guid.NewGuid();
        new BorrowerId(uuid).Should().Be(new BorrowerId(uuid));
        new BorrowerId(uuid).Should().NotBe(new BorrowerId(Guid.NewGuid()));
        new BorrowerId(uuid).ToString().Should().Be(uuid.ToString());
    }
}
