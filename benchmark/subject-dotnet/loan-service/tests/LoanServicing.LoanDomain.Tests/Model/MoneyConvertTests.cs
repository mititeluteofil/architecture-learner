using FluentAssertions;
using LoanServicing.LoanDomain.Error;
using LoanServicing.LoanDomain.Model;

namespace LoanServicing.LoanDomain.Tests.Model;

public class MoneyConvertTests
{
    private static readonly Currency EUR = Currency.GetInstance("EUR");
    private static readonly Currency USD = Currency.GetInstance("USD");
    private static readonly Currency JPY = Currency.GetInstance("JPY");

    [Fact]
    public void converts_and_rounds_to_target_minor_unit()
    {
        var usd = new Money(10.00m, USD);
        usd.ConvertTo(EUR, 0.9255m, RoundingMode.HalfEven).Should().Be(new Money(9.26m, EUR)); // 9.255 -> tie -> even
        usd.ConvertTo(EUR, 0.9255m, RoundingMode.Down).Should().Be(new Money(9.25m, EUR));
        Money yen = usd.ConvertTo(JPY, 150.5m, RoundingMode.HalfEven);
        yen.Amount.Should().Be(1505m);
        yen.Amount.Scale.Should().Be(0);
    }

    [Fact]
    public void rejects_non_positive_rate()
    {
        var usd = new Money(1m, USD);
        Action act = () => usd.ConvertTo(EUR, 0m, RoundingMode.HalfEven);
        act.Should().Throw<InvalidAmount>();
    }
}
