using FluentAssertions;
using LoanServicing.LoanService.Domain.Error;
using LoanServicing.LoanService.Domain.Model;
using LoanServicing.LoanService.Domain.Service;

namespace LoanServicing.LoanService.Domain.Tests.Model;

/// <summary>
/// Table-driven check of the ADR-0003 transitions (plus cure from ADR-0006): all 5 x 5 (from, to)
/// rows. Each row runs every command on a loan in <c>from</c> and asserts that <c>to</c> is
/// reached only when the row is allowed. A same-state row is never a transition.
/// </summary>
public class LoanTransitionTest
{
    private static readonly Currency Eur = Currency.Of("EUR");
    private static readonly DateOnly D1 = new(2025, 1, 10);
    private static readonly DateOnly D2 = new(2025, 2, 10);
    private static readonly DateOnly Far = new(2030, 1, 1);
    private static readonly DelinquencyPolicy Strict = DelinquencyPolicy.Standard();
    private static readonly DelinquencyPolicy Lenient = new(100_000);

    public enum S { Draft, Active, Delinquent, PaidInFull, Closed }

    private static Money EurAmount(string amount) =>
        new(decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture), Eur);

    private static Loan LoanIn(S s)
    {
        var loan = Loan.Originate(
            LoanId.NewId(), new BorrowerId(Guid.NewGuid()), EurAmount("100.00"), new InterestRate(12m), new Term(12), D1.AddMonths(1));
        switch (s)
        {
            case S.Draft:
                break;
            case S.Active:
                loan.Activate(D1);
                break;
            case S.Delinquent:
                loan.Activate(D1);
                loan.EvaluateDelinquency(D1.AddMonths(3), Strict);
                break;
            case S.PaidInFull:
                loan.Activate(D1);
                loan.ApplyPayment(new PaymentId(Guid.NewGuid()), EurAmount("200.00"), D1);
                break;
            case S.Closed:
                loan.Activate(D1);
                loan.ApplyPayment(new PaymentId(Guid.NewGuid()), EurAmount("200.00"), D1);
                loan.Close(D1);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(s));
        }

        return loan;
    }

    private static S Classify(LoanState state) => state switch
    {
        Draft => S.Draft,
        Active => S.Active,
        Delinquent => S.Delinquent,
        PaidInFull => S.PaidInFull,
        Closed => S.Closed,
        _ => throw new ArgumentOutOfRangeException(nameof(state)),
    };

    private static readonly (S From, S To)[] Allowed =
    [
        (S.Draft, S.Active),
        (S.Active, S.Delinquent),
        (S.Active, S.PaidInFull),
        (S.Delinquent, S.Active),
        (S.Delinquent, S.PaidInFull),
        (S.PaidInFull, S.Closed),
    ];

    public static TheoryData<S, S, bool> Rows()
    {
        var rows = new TheoryData<S, S, bool>();
        foreach (var from in Enum.GetValues<S>())
        {
            foreach (var to in Enum.GetValues<S>())
            {
                rows.Add(from, to, Allowed.Contains((from, to)));
            }
        }

        return rows;
    }

    private static readonly Action<Loan>[] Commands =
    [
        l => l.Activate(D2),
        l => l.ApplyPayment(new PaymentId(Guid.NewGuid()), EurAmount("200.00"), Far),
        l => l.EvaluateDelinquency(Far, Strict),
        l => l.EvaluateDelinquency(Far, Lenient),
        l => l.Close(Far),
    ];

    [Fact]
    public void table_has_25_rows()
    {
        Rows().Should().HaveCount(25);
    }

    [Theory]
    [MemberData(nameof(Rows))]
    public void transition(S from, S to, bool allowed)
    {
        var reached = 0;
        foreach (var command in Commands)
        {
            var loan = LoanIn(from);
            try
            {
                command(loan);
                if (Classify(loan.State) == to && from != to)
                {
                    reached++;
                }
            }
            catch (IllegalTransition expected)
            {
                expected.From.Should().Be(loan.State.StateName);
            }
        }

        reached.Should().Be(allowed ? 1 : 0);
    }
}
