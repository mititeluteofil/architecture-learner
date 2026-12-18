using FluentAssertions;
using LoanServicing.Loans.Domain.Error;
using LoanServicing.Loans.Domain.Model;

namespace LoanServicing.Loans.Domain.Tests.Model;

public class LoanTransitionTableTest
{
    private static readonly DateOnly Day = new(2025, 3, 1);
    private static readonly Currency Euro = Currency.GetInstance("EUR");

    private static Money Eur(string amount) =>
        new(decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture), Euro);

    private static Loan NewDraft() => Loan.Originate(LoanId.NewId(), new BorrowerId(Guid.NewGuid()), Eur("10"),
        new InterestRate(0m), new Term(1), Day.AddMonths(1));

    private static Loan Activated(Loan loan)
    {
        loan.Activate(Day);
        return loan;
    }

    private static Loan Paid(Loan loan)
    {
        loan.ApplyPayment(new PaymentId(Guid.NewGuid()), Eur("10"), Day);
        return loan;
    }

    private static Loan Delinquent()
    {
        var loan = Activated(NewDraft());
        loan.MarkDelinquent(Day, 3);
        return loan;
    }

    private static Loan Closed()
    {
        var loan = Paid(Activated(NewDraft()));
        loan.Close(Day);
        return loan;
    }

    private static readonly Dictionary<string, Func<Loan, Loan>> Commands = new()
    {
        ["activate"] = l => { l.Activate(Day); return l; },
        ["markDelinquent"] = l => { l.MarkDelinquent(Day, 3); return l; },
        ["cure"] = l => { l.Cure(Day); return l; },
        ["applyPayment"] = Paid,
        ["close"] = l => { l.Close(Day); return l; },
    };

    private static readonly Dictionary<string, Func<Loan>> States = new()
    {
        ["Draft"] = NewDraft,
        ["Active"] = () => Activated(NewDraft()),
        ["Delinquent"] = Delinquent,
        ["PaidInFull"] = () => Paid(Activated(NewDraft())),
        ["Closed"] = Closed,
    };

    /// <summary>from-state/command to resulting state name; absent when refused.</summary>
    private static readonly Dictionary<string, string> Allowed = new()
    {
        ["Draft/activate"] = "Active",
        ["Active/markDelinquent"] = "Delinquent",
        ["Delinquent/cure"] = "Active",
        ["Active/applyPayment"] = "PaidInFull",
        ["Delinquent/applyPayment"] = "PaidInFull",
        ["PaidInFull/close"] = "Closed",
    };

    private static IEnumerable<(string From, string Command, string? ExpectedTo)> AllRows() =>
        States.Keys.SelectMany(from => Commands.Keys.Select(cmd =>
            (from, cmd, Allowed.GetValueOrDefault($"{from}/{cmd}"))));

    public static TheoryData<string, string, string?> Rows()
    {
        var data = new TheoryData<string, string, string?>();
        foreach (var (from, command, expectedTo) in AllRows())
        {
            data.Add(from, command, expectedTo);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Rows))]
    public void Every_state_and_command(string from, string command, string? expectedTo)
    {
        var loan = States[from]();
        var apply = Commands[command];
        if (expectedTo is null)
        {
            var act = () => apply(loan);
            var thrown = act.Should().Throw<IllegalTransition>().Which;
            thrown.Code.Should().Be("illegal-transition");
            thrown.From.Should().Be(from);
        }
        else
        {
            apply(loan).State.GetType().Name.Should().Be(expectedTo);
        }
    }

    [Fact(DisplayName = "the table has 25 rows")]
    public void Has_25_rows() => AllRows().Count().Should().Be(25);

    [Fact(DisplayName = "allowed (from, to) pairs are exactly the ADR-0003 table plus cure")]
    public void Allowed_pairs_match_adr()
    {
        var pairs = AllRows().Where(r => r.ExpectedTo is not null).Select(r => $"{r.From}->{r.ExpectedTo}").ToHashSet();
        pairs.Should().BeEquivalentTo(new[]
        {
            "Draft->Active",
            "Active->Delinquent", "Active->PaidInFull",
            "Delinquent->Active", "Delinquent->PaidInFull",
            "PaidInFull->Closed",
        });

        // observed behaviour agrees with the expectations above
        var observed = new HashSet<string>();
        foreach (var from in States.Keys)
        {
            foreach (var command in Commands.Values)
            {
                try
                {
                    observed.Add($"{from}->{command(States[from]()).State.GetType().Name}");
                }
                catch (IllegalTransition)
                {
                    // not an allowed move
                }
            }
        }

        observed.Should().BeEquivalentTo(pairs);
    }

    [Fact(DisplayName = "every LoanState subtype is covered by the table")]
    public void Every_state_subtype_is_a_table_row()
    {
        var subtypes = typeof(LoanState).GetNestedTypes().Where(t => t.IsSubclassOf(typeof(LoanState))).Select(t => t.Name);
        States.Keys.Should().BeEquivalentTo(subtypes);
    }
}
