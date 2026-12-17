using FluentAssertions;
using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using LoanServicing.LoanService.Domain.Model;

namespace LoanServicing.LoanService.Domain.Tests.Model;

public class MoneyPropertiesTest
{
    private static readonly Currency Eur = Currency.Of("EUR");

    public static class Arbs
    {
        // ±1e12 cents, built from two int generators since Gen.Choose has no long overload.
        public static Arbitrary<Money> Amounts() =>
            Gen.Choose(-1_000_000, 999_999)
                .SelectMany(hi => Gen.Choose(0, 999_999).Select(lo => hi * 1_000_000L + lo))
                .Select(cents => new Money(new decimal(cents) / 100m, Eur))
                .ToArbitrary();
    }

    [Property(MaxTest = 1000, Arbitrary = [typeof(Arbs)])]
    public void addition_is_associative_within_one_currency(Money a, Money b, Money c)
    {
        a.Plus(b).Plus(c).Should().Be(a.Plus(b.Plus(c)));
    }
}
