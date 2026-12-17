using FluentAssertions;
using LoanServicing.LoanService.Application.Error;
using LoanServicing.LoanService.Domain.Model;

namespace LoanServicing.LoanService.Adapter.Persistence.Tests;

public class JdbcLoanRepositoryTest
{
    private readonly PostgresFixture _db = new();

    public JdbcLoanRepositoryTest() => _db.Clean();

    private Loan RoundTrip(Loan loan)
    {
        _db.InTx(() => _db.Loans.Save(loan));
        return _db.Loans.FindById(loan.Id)!;
    }

    private static void AssertSame(Loan loaded, Loan saved)
    {
        loaded.Should().Be(saved);
        loaded.Borrower.Should().Be(saved.Borrower);
        loaded.Principal.Should().Be(saved.Principal);
        loaded.Rate.Should().Be(saved.Rate);
        loaded.Term.Should().Be(saved.Term);
        loaded.Schedule.Should().Be(saved.Schedule);
        loaded.State.Should().Be(saved.State);
        loaded.Outstanding.Should().Be(saved.Outstanding);
        loaded.PullEvents().Should().BeEmpty();
    }

    [Fact]
    public void a_draft_loan_survives_the_round_trip()
    {
        var saved = Loans.Draft();
        var loaded = RoundTrip(saved);
        AssertSame(loaded, saved);
        loaded.State.Should().Be(new Draft());
        loaded.Schedule.Installments.Should().HaveCount(12);
    }

    [Fact]
    public void an_active_loan_survives_the_round_trip()
    {
        var saved = Loans.Active();
        AssertSame(RoundTrip(saved), saved);
        saved.State.Should().Be(new Active(Loans.Activated));
    }

    [Fact]
    public void a_partially_paid_loan_keeps_every_paid_amount()
    {
        var saved = Loans.PartiallyPaid();
        var loaded = RoundTrip(saved);
        AssertSame(loaded, saved);
        loaded.Schedule.Installments[0].InterestPaid.Amount.Should().Be(6.00m);
    }

    [Fact]
    public void a_delinquent_loan_keeps_its_since_date_and_days_past_due()
    {
        var saved = Loans.Delinquent();
        var loaded = RoundTrip(saved);
        AssertSame(loaded, saved);
        loaded.State.Should().BeOfType<Delinquent>().Which.DaysPastDue.Should().BePositive();
    }

    [Fact]
    public void a_paid_in_full_loan_survives_the_round_trip()
    {
        var saved = Loans.PaidInFull();
        var loaded = RoundTrip(saved);
        AssertSame(loaded, saved);
        loaded.State.Should().BeOfType<PaidInFull>();
        loaded.Outstanding.IsZero.Should().BeTrue();
    }

    [Fact]
    public void a_closed_loan_survives_the_round_trip()
    {
        var saved = Loans.Closed();
        var loaded = RoundTrip(saved);
        AssertSame(loaded, saved);
        loaded.State.Should().Be(new Closed(new DateOnly(2025, 2, 2)));
    }

    [Fact]
    public void an_unknown_loan_is_empty() => _db.Loans.FindById(LoanId.NewId()).Should().BeNull();

    [Fact]
    public void the_version_starts_at_one_and_grows_with_every_save()
    {
        var loan = Loans.Draft();
        loan.Version.Should().Be(0);

        var first = RoundTrip(loan);
        first.Version.Should().Be(1);

        first.Activate(Loans.Activated);
        _db.InTx(() => _db.Loans.Save(first));
        var second = _db.Loans.FindById(first.Id)!;
        second.Version.Should().Be(2);
        second.State.Should().Be(new Active(Loans.Activated));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("6")]
    [InlineData("6.5")]
    [InlineData("5.25")]
    [InlineData("4.1234")]
    [InlineData("100")]
    public void interest_rates_come_back_without_the_columns_padding(string rate)
    {
        var loaded = RoundTrip(Loans.Draft(rate));
        loaded.Rate.AnnualPercent.ToString(System.Globalization.CultureInfo.InvariantCulture).Should().Be(rate);
    }

    [Fact]
    public void a_rate_with_more_than_four_decimals_is_rejected_and_nothing_is_saved()
    {
        var loan = Loans.Draft("5.12345");
        var act = () => _db.InTx(() => _db.Loans.Save(loan));
        act.Should().Throw<ArgumentException>().WithMessage("*4 decimals*");
        _db.Count("loans").Should().Be(0);
        _db.Count("installments").Should().Be(0);
    }

    [Fact]
    public void a_rate_with_only_trailing_zeros_beyond_four_decimals_is_accepted()
    {
        var saved = Loans.Draft("6.500000");
        RoundTrip(saved).Rate.AnnualPercent.Should().Be(6.5m);
    }

    [Fact]
    public void saving_a_stale_loan_throws_concurrent_modification()
    {
        var saved = Loans.Active();
        _db.InTx(() => _db.Loans.Save(saved));

        var mine = _db.Loans.FindById(saved.Id)!;
        var theirs = _db.Loans.FindById(saved.Id)!;
        theirs.ApplyPayment(Loans.PaymentId(), Loans.EurAmount("50.00"), new DateOnly(2025, 2, 1));
        _db.InTx(() => _db.Loans.Save(theirs));

        mine.ApplyPayment(Loans.PaymentId(), Loans.EurAmount("70.00"), new DateOnly(2025, 2, 1));
        var act = () => _db.InTx(() => _db.Loans.Save(mine));
        act.Should().Throw<ConcurrentModification>().Which.LoanId.Should().Be(saved.Id.Value);

        var stored = _db.Loans.FindById(saved.Id)!;
        stored.Version.Should().Be(2);
        stored.Schedule.Should().Be(theirs.Schedule);
    }

    [Fact]
    public void a_failed_save_leaves_the_installments_of_the_winner_untouched()
    {
        var saved = Loans.Active();
        _db.InTx(() => _db.Loans.Save(saved));
        var stale = _db.Loans.FindById(saved.Id)!;
        var winner = _db.Loans.FindById(saved.Id)!;
        winner.ApplyPayment(Loans.PaymentId(), Loans.EurAmount("50.00"), new DateOnly(2025, 2, 1));
        _db.InTx(() => _db.Loans.Save(winner));

        stale.ApplyPayment(Loans.PaymentId(), Loans.EurAmount("999.00"), new DateOnly(2025, 2, 1));
        var act = () => _db.InTx(() => _db.Loans.Save(stale));
        act.Should().Throw<ConcurrentModification>();

        _db.Loans.FindById(saved.Id)!.Schedule.Should().Be(winner.Schedule);
    }

    [Fact]
    public void saving_a_new_loan_twice_fails_because_the_second_copy_still_has_version_zero()
    {
        var loan = Loans.Draft();
        _db.InTx(() => _db.Loans.Save(loan));
        var act = () => _db.InTx(() => _db.Loans.Save(loan));
        act.Should().Throw<ConcurrentModification>();
    }

    [Fact]
    public async Task two_threads_saving_the_same_version_let_exactly_one_win()
    {
        var saved = Loans.Active();
        _db.InTx(() => _db.Loans.Save(saved));
        using var bothLoaded = new Barrier(2);
        var tasks = new[] { "30.00", "40.00" }
            .Select(amount => Task.Factory.StartNew(
                () => _db.Db.InTransaction(() =>
                {
                    var loan = _db.Loans.FindById(saved.Id)!;
                    bothLoaded.SignalAndWait(TimeSpan.FromSeconds(20)).Should().BeTrue();
                    loan.ApplyPayment(Loans.PaymentId(), Loans.EurAmount(amount), new DateOnly(2025, 2, 1));
                    _db.Loans.Save(loan);
                    return true;
                }),
                TaskCreationOptions.LongRunning))
            .ToList();

        var wins = 0;
        var conflicts = 0;
        foreach (var task in tasks)
        {
            try
            {
                wins += await task ? 1 : 0;
            }
            catch (ConcurrentModification)
            {
                conflicts++;
            }
        }

        wins.Should().Be(1);
        conflicts.Should().Be(1);
        var stored = _db.Loans.FindById(saved.Id)!;
        stored.Version.Should().Be(2);
        // Exactly one of the two payments is in the schedule, not both and not a mix.
        var paid = stored.Schedule.Installments.Sum(i => i.PrincipalPaid.Plus(i.InterestPaid).Amount);
        paid.Should().BeOneOf(30.00m, 40.00m);
    }

    [Fact]
    public void only_changed_installments_are_rewritten()
    {
        var saved = Loans.Active();
        _db.InTx(() => _db.Loans.Save(saved));
        var before = RowVersions();

        var loan = _db.Loans.FindById(saved.Id)!;
        // Settles installment 1 (about 103.28) and spills into installment 2.
        loan.ApplyPayment(Loans.PaymentId(), Loans.EurAmount("110.00"), new DateOnly(2025, 2, 1));
        _db.InTx(() => _db.Loans.Save(loan));
        var after = RowVersions();

        after.Should().HaveSameCount(before);
        after[1].Should().NotBe(before[1]);
        after[2].Should().NotBe(before[2]);
        for (var number = 3; number <= 12; number++)
        {
            after[number].Should().Be(before[number], "installment " + number);
        }
    }

    [Fact]
    public void saving_requires_a_transaction()
    {
        var act = () => _db.Loans.Save(Loans.Draft());
        act.Should().Throw<InvalidOperationException>();
        _db.Count("loans").Should().Be(0);
    }

    /// <summary>Postgres' hidden xmin changes whenever a row is written, so an untouched row keeps its value.</summary>
    private Dictionary<int, string> RowVersions() =>
        _db.Db.Query("SELECT number, CAST(xmin AS text) AS written FROM installments", rs => (rs.GetInt32(0), rs.GetString(1)))
            .ToDictionary(r => r.Item1, r => r.Item2);
}
