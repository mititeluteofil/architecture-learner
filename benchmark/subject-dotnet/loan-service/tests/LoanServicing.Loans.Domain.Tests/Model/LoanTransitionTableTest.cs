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

    private static Loan NewDraft() => Loan.Draft(LoanId.NewId(), new BorrowerId(Guid.NewGuid()), Eur("10"));

    private static readonly Dictionary<string, Func<Loan, Loan>> Commands = new()
    {
        ["activate"] = l => l.Activate(Day),
        ["markDelinquent"] = l => l.MarkDelinquent(Day, 3),
        ["cure"] = l => l.Cure(Day),
        ["applyPayment"] = l => l.ApplyPayment(Eur("10"), Day),
        ["close"] = l => l.Close(Day),
    };

    private static readonly Dictionary<string, Func<Loan>> States = new()
    {
        ["Draft"] = NewDraft,
        ["Active"] = () => NewDraft().Activate(Day),
        ["Delinquent"] = () => NewDraft().Activate(Day).MarkDelinquent(Day, 3),
        ["PaidInFull"] = () => NewDraft().Activate(Day).ApplyPayment(Eur("10"), Day),
        ["Closed"] = () => NewDraft().Activate(Day).ApplyPayment(Eur("10"), Day).Close(Day),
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
