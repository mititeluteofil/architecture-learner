using FluentAssertions;
using LoanServicing.LoanService.Domain.Error;
using LoanServicing.LoanService.Domain.Model;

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

    public enum S { Draft, Active, Delinquent, PaidInFull, Closed }

    private static Loan LoanIn(S s)
    {
        var draft = Loan.Draft(LoanId.NewId(), new BorrowerId(Guid.NewGuid()), new Money(100.00m, Eur));
        return s switch
        {
            S.Draft => draft,
            S.Active => draft.Activate(D1),
            S.Delinquent => draft.Activate(D1).MarkDelinquent(D1, 10),
            S.PaidInFull => draft.Activate(D1).ApplyPayment(draft.Principal, D1),
            S.Closed => draft.Activate(D1).ApplyPayment(draft.Principal, D1).Close(D1),
            _ => throw new ArgumentOutOfRangeException(nameof(s)),
        };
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

    private static readonly Func<Loan, Loan>[] Commands =
    [
        l => l.Activate(D2),
        l => l.ApplyPayment(l.Principal, D2),
        l => l.MarkDelinquent(D2, 10),
        l => l.Cure(D2),
        l => l.Close(D2),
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
                var result = command(loan);
                if (Classify(result.State) == to && from != to)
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
