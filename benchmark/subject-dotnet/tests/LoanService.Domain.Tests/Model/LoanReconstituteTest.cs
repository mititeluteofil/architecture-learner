using FluentAssertions;
using LoanServicing.LoanService.Domain.Model;

namespace LoanServicing.LoanService.Domain.Tests.Model;

public class LoanReconstituteTest
{
    private static readonly Currency Eur = Currency.Of("EUR");
    private static readonly Currency Usd = Currency.Of("USD");

    private static Loan Original() =>
        Loan.Originate(
            LoanId.NewId(), new BorrowerId(Guid.NewGuid()), new Money(1200.00m, Eur), new InterestRate(6m), new Term(12),
            new DateOnly(2026, 2, 1));

    private static Loan Rebuild(Loan o, LoanState? state, long version, Money? principal = null) =>
        Loan.Reconstitute(o.Id, o.Borrower, principal ?? o.Principal, o.Rate, o.Term, o.Schedule, state!, version);

    [Fact]
    public void rebuilds_the_loan_with_its_state_and_version_and_records_no_events()
    {
        var original = Original();
        var state = new Delinquent(new DateOnly(2026, 3, 5), 34);

        var loan = Rebuild(original, state, 7);

        loan.Should().Be(original);
        loan.State.Should().Be(state);
        loan.Version.Should().Be(7);
        loan.Schedule.Should().Be(original.Schedule);
        loan.PullEvents().Should().BeEmpty();
    }

    [Fact]
    public void a_reconstituted_loan_keeps_working_like_any_other()
    {
        var loan = Rebuild(Original(), new Draft(), 1);

        loan.Activate(new DateOnly(2026, 1, 15));

        loan.State.Should().Be(new Active(new DateOnly(2026, 1, 15)));
        loan.PullEvents().Should().HaveCount(1);
    }

    [Fact]
    public void rejects_a_negative_version()
    {
        var original = Original();
        var act = () => Rebuild(original, new Draft(), -1);
        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void rejects_a_schedule_in_another_currency()
    {
        var original = Original();
        var act = () => Rebuild(original, new Draft(), 1, new Money(1200.00m, Usd));
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void rejects_missing_parts()
    {
        var original = Original();
        var act = () => Rebuild(original, null, 1);
        act.Should().Throw<ArgumentNullException>();
    }
}
