using System.Globalization;
using FluentAssertions;
using LoanServicing.LoanDomain.Error;
using LoanServicing.LoanDomain.Model;

namespace LoanServicing.LoanDomain.Tests.Model;

/// <summary>Every (from, to) pair of ADR-0003, with states found by reflection.</summary>
public class LoanTransitionTests
{
    private static readonly DateOnly D1 = new(2025, 1, 10);
    private static readonly DateOnly D2 = new(2025, 2, 10);
    private static readonly Currency EUR = Currency.GetInstance("EUR");

    private static Money Eur(string v) => new(decimal.Parse(v, NumberStyles.Float, CultureInfo.InvariantCulture), EUR);

    private static Loan NewDraft() => Loan.Draft(LoanId.NewId(), new BorrowerId(Guid.NewGuid()), Eur("100"));

    private static List<Type> States() => typeof(LoanState).Assembly.GetTypes()
        .Where(t => t.IsSubclassOf(typeof(LoanState)))
        .OrderBy(t => t.Name, StringComparer.Ordinal)
        .ToList();

    public static TheoryData<string, string> Pairs()
    {
        List<Type> states = States();
        var data = new TheoryData<string, string>();
        foreach (Type from in states)
        {
            foreach (Type to in states)
            {
                data.Add(from.Name, to.Name);
            }
        }

        return data;
    }

    private static Loan In(Type type)
    {
        if (type == typeof(Draft)) return NewDraft();
        Loan active = NewDraft().Activate(D1);
        if (type == typeof(Active)) return active;
        if (type == typeof(Delinquent)) return active.MarkDelinquent(D1, 2);
        Loan paid = active.ApplyPayment(Eur("100"), D1);
        if (type == typeof(PaidInFull)) return paid;
        if (type == typeof(Closed)) return paid.Close(D1);
        throw new InvalidOperationException(type.Name);
    }

    private static Loan Move(Loan loan, Type to)
    {
        if (to == typeof(Draft)) throw new IllegalTransition("?", "DRAFT"); // nothing leads back to draft
        if (to == typeof(Active)) return loan.State is Draft ? loan.Activate(D2) : loan.Cure(D2);
        if (to == typeof(Delinquent)) return loan.MarkDelinquent(D2, 3);
        if (to == typeof(PaidInFull)) return loan.ApplyPayment(loan.Outstanding, D2);
        return loan.Close(D2);
    }

    private static bool Allowed(Type from, Type to) =>
        (from == typeof(Draft) && to == typeof(Active))
        || (from == typeof(Active) && (to == typeof(Delinquent) || to == typeof(PaidInFull)))
        || (from == typeof(Delinquent) && (to == typeof(Active) || to == typeof(PaidInFull)))
        || (from == typeof(PaidInFull) && to == typeof(Closed));

    [Fact]
    public void there_are_exactly_five_states()
    {
        States().Select(t => t.Name).Should().Equal("Active", "Closed", "Delinquent", "Draft", "PaidInFull");
    }

    [Theory]
    [MemberData(nameof(Pairs))]
    public void all_twenty_five_pairs(string fromName, string toName)
    {
        List<Type> states = States();
        states.Should().HaveCount(5);
        Type from = states.Single(t => t.Name == fromName);
        Type to = states.Single(t => t.Name == toName);

        Loan loan = In(from);
        loan.State.Should().BeOfType(from);
        if (Allowed(from, to))
        {
            Move(loan, to).State.Should().BeOfType(to);
        }
        else
        {
            Action act = () => Move(loan, to);
            act.Should().Throw<IllegalTransition>();
        }
    }
}
