using System.Globalization;
using FluentAssertions;
using LoanServicing.LoanDomain.Error;
using LoanServicing.LoanDomain.Model;
using LoanServicing.LoanDomain.Service;

namespace LoanServicing.LoanDomain.Tests.Model;

/// <summary>
/// Every (from, to) pair of ADR-0003, with states found by reflection. Targets reached by a command (activate,
/// payment, close) throw <see cref="IllegalTransition"/> when not allowed; the delinquency evaluation never throws,
/// it simply leaves the state alone.
/// </summary>
public class LoanTransitionTests
{
    private static readonly DateOnly D1 = new(2025, 1, 10);
    private static readonly DateOnly D2 = new(2025, 2, 10);

    /// <summary>30 days after the first installment fell due.</summary>
    private static readonly DateOnly OVERDUE = D1.AddDays(30);

    private static readonly Currency EUR = Currency.GetInstance("EUR");
    private static readonly DelinquencyPolicy POLICY = DelinquencyPolicy.Standard();

    private static Money Eur(string v) => new(decimal.Parse(v, NumberStyles.Float, CultureInfo.InvariantCulture), EUR);

    private static Loan NewDraft() =>
        Loan.Originate(LoanId.NewId(), new BorrowerId(Guid.NewGuid()), Eur("100"), InterestRate.OfPercent("12"), new Term(3), D1);

    private static void PayAll(Loan loan, DateOnly on) => loan.ApplyPayment(PaymentId.NewId(), loan.Schedule.TotalOutstanding(), on);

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

    /// <summary>Builds a loan in the given state.</summary>
    private static Loan In(Type type)
    {
        Loan loan = NewDraft();
        if (type == typeof(Draft)) return loan;
        loan.Activate(D1);
        if (type == typeof(Active)) return loan;
        if (type == typeof(Delinquent))
        {
            loan.EvaluateDelinquency(OVERDUE, POLICY);
            return loan;
        }

        PayAll(loan, D1);
        if (type == typeof(PaidInFull)) return loan;
        if (type == typeof(Closed))
        {
            loan.Close(D1);
            return loan;
        }

        throw new InvalidOperationException(type.Name);
    }

    /// <summary>Tries to move the loan to the target state.</summary>
    private static void Move(Loan loan, Type to)
    {
        if (to == typeof(Draft)) throw new IllegalTransition("?", "DRAFT"); // nothing leads back to draft
        if (to == typeof(Active))
        {
            if (loan.State is Delinquent)
            {
                // cure: settle the overdue installment, then re-evaluate
                Installment first = loan.Schedule.Installments[0];
                loan.ApplyPayment(PaymentId.NewId(), first.PrincipalDue.Plus(first.InterestDue), D2);
                loan.EvaluateDelinquency(D2, POLICY);
            }
            else
            {
                loan.Activate(D2);
            }
        }
        else if (to == typeof(Delinquent))
        {
            loan.EvaluateDelinquency(OVERDUE, POLICY);
        }
        else if (to == typeof(PaidInFull))
        {
            PayAll(loan, D2);
        }
        else
        {
            loan.Close(D2);
        }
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
        LoanState before = loan.State;
        if (Allowed(from, to))
        {
            Move(loan, to);
            loan.State.Should().BeOfType(to);
        }
        else if (to == typeof(Delinquent))
        {
            Move(loan, to);
            loan.State.Should().Be(before);
        }
        else
        {
            Action act = () => Move(loan, to);
            act.Should().Throw<IllegalTransition>();
            loan.State.Should().Be(before);
        }
    }
}
