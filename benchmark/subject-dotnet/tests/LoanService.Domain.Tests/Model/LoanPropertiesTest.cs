using FluentAssertions;
using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using LoanServicing.LoanService.Domain.Model;

namespace LoanServicing.LoanService.Domain.Tests.Model;

/// <summary>ADR-0012 properties, 1000 tries each.</summary>
public class LoanPropertiesTest
{
    private static readonly Currency Eur = Currency.Of("EUR");
    private static readonly Currency Jpy = Currency.Of("JPY");
    private static readonly DateOnly FirstDue = new(2025, 2, 28);

    public sealed record Scenario(Money Principal, InterestRate Rate, Term Term, IReadOnlyList<long> Payments);

    public static class Arbs
    {
        public static Arbitrary<Scenario> Scenarios()
        {
            var principals = Gen.OneOf(
                Gen.Choose(1, 1_000_000_000).Select(c => new Money(new decimal(c) / 100m, Eur)),
                Gen.Choose(1, 100_000_000).Select(c => new Money(new decimal(c), Jpy)));
            var rates = Gen.Choose(0, 10_000).Select(i => new InterestRate(new decimal(i) / 100m));
            var terms = Gen.Choose(1, 360).Select(m => new Term(m));
            var payments = Gen.Choose(0, 15).SelectMany(size =>
                Gen.Choose(1, 300_000_000).Select(u => (long)u).ArrayOf(size).Select(a => (IReadOnlyList<long>)a));
            var gen = principals.SelectMany(p => rates.SelectMany(r => terms.SelectMany(t =>
                payments.Select(pay => new Scenario(p, r, t, pay)))));
            return gen.ToArbitrary();
        }
    }

    private static Money Pay(Currency currency, long units) =>
        new(new decimal(units) / (decimal)Math.Pow(10, currency.DefaultFractionDigits), currency);

    private static Loan ActiveLoan(Scenario s)
    {
        var loan = Loan.Originate(LoanId.NewId(), new BorrowerId(Guid.NewGuid()), s.Principal, s.Rate, s.Term, FirstDue);
        loan.Activate(FirstDue.AddMonths(-1));
        return loan;
    }

    private static void ApplyAll(Loan loan, Scenario s, Action<Loan> afterEach)
    {
        var currency = s.Principal.Currency;
        foreach (var units in s.Payments)
        {
            if (loan.State is PaidInFull)
            {
                break;
            }

            loan.ApplyPayment(new PaymentId(Guid.NewGuid()), Pay(currency, units), FirstDue);
            afterEach(loan);
        }
    }

    [Property(MaxTest = 1000, Arbitrary = [typeof(Arbs)])]
    public void schedule_principal_sums_to_loan_principal(Scenario s)
    {
        var loan = ActiveLoan(s);
        var sum = Money.Zero(s.Principal.Currency);
        foreach (var i in loan.Schedule.Installments)
        {
            sum = sum.Plus(i.PrincipalDue);
        }

        sum.Should().Be(s.Principal);
        loan.Schedule.Installments.Should().HaveCount(s.Term.Months);
    }

    [Property(MaxTest = 1000, Arbitrary = [typeof(Arbs)])]
    public void payments_never_make_balances_negative(Scenario s)
    {
        var loan = ActiveLoan(s);
        ApplyAll(loan, s, l =>
        {
            l.Outstanding.IsNegative.Should().BeFalse();
            foreach (var i in l.Schedule.Installments)
            {
                i.PrincipalPaid.IsNegative.Should().BeFalse();
                i.InterestPaid.IsNegative.Should().BeFalse();
                i.PrincipalOutstanding.IsNegative.Should().BeFalse();
                i.InterestOutstanding.IsNegative.Should().BeFalse();
            }
        });
    }

    [Property(MaxTest = 1000, Arbitrary = [typeof(Arbs)])]
    public void outstanding_equals_principal_minus_principal_paid(Scenario s)
    {
        var loan = ActiveLoan(s);
        ApplyAll(loan, s, l => AssertOutstandingInvariant(l, s.Principal));
        AssertOutstandingInvariant(loan, s.Principal);
    }

    private static void AssertOutstandingInvariant(Loan loan, Money principal)
    {
        var paid = Money.Zero(principal.Currency);
        foreach (var i in loan.Schedule.Installments)
        {
            paid = paid.Plus(i.PrincipalPaid);
        }

        loan.Outstanding.Should().Be(principal.Minus(paid));
    }
}
