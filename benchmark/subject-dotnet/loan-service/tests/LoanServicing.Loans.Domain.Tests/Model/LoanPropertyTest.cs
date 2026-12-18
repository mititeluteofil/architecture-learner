using FluentAssertions;
using FsCheck;
using FsCheck.Fluent;
using LoanServicing.Loans.Domain.Model;

namespace LoanServicing.Loans.Domain.Tests.Model;

/// <summary>ADR-0012 properties, 1000 tries each.</summary>
public class LoanPropertyTest
{
    private static readonly Currency Euro = Currency.GetInstance("EUR");
    private static readonly DateOnly FirstDue = new(2025, 1, 31);
    private static readonly Config Tries = Config.QuickThrowOnFailure.WithMaxTest(1000);

    private static Money Cents(long cents) => new(cents / 100m, Euro);

    private static readonly Gen<Money> Principals = Gen.Choose(1, 1_000_000_000).Select(c => Cents(c));

    private static readonly Gen<InterestRate> Rates = Gen.Choose(0, 10000).Select(c => new InterestRate(c / 100m));

    private static readonly Gen<Term> Terms = Gen.Choose(1, 360).Select(m => new Term(m));

    private static readonly Gen<List<Money>> Payments =
        Gen.Choose(1, 500_000_000).Select(c => Cents(c)).ListOf(12).Select(l => l.ToList())
            .Zip(Gen.Choose(0, 12)).Select(p => p.Item1.Take(p.Item2).ToList());

    private static readonly Gen<long> Longs = Gen.OneOf(
        ArbMap.Default.GeneratorFor<long>(),
        Gen.Elements(long.MinValue, long.MaxValue, 0L, -1L, 1L));

    private static Loan Active(Money principal, InterestRate rate, Term term)
    {
        var loan = Loan.Originate(LoanId.NewId(), new BorrowerId(Guid.NewGuid()), principal, rate, term, FirstDue);
        loan.Activate(FirstDue);
        return loan;
    }

    private static Gen<(Money Principal, InterestRate Rate, Term Term)> Loans() =>
        from p in Principals
        from r in Rates
        from t in Terms
        select (p, r, t);

    [Fact(DisplayName = "schedule principal sums to the loan principal")]
    public void Schedule_principal_sums_to_loan_principal() =>
        Check.One(Tries, Prop.ForAll(Arb.From(Loans()), x =>
        {
            var schedule = RepaymentSchedule.Annuity(x.Principal, x.Rate, x.Term, FirstDue);
            var total = Money.Zero(Euro);
            foreach (var installment in schedule.Installments)
            {
                total = total.Plus(installment.PrincipalDue);
            }

            schedule.Installments.Should().HaveCount(x.Term.Months);
            total.Should().Be(x.Principal);
            return true;
        }));

    [Fact(DisplayName = "payments never make a balance negative")]
    public void Payments_never_make_a_balance_negative() =>
        Check.One(Tries, Prop.ForAll(Arb.From(Loans().Zip(Payments)), x =>
        {
            var ((principal, rate, term), payments) = x;
            var loan = Active(principal, rate, term);
            foreach (var payment in payments)
            {
                if (loan.State is LoanState.PaidInFull)
                {
                    break;
                }

                var result = loan.ApplyPayment(new PaymentId(Guid.NewGuid()), payment, FirstDue);
                result.Excess.Amount.Should().BeGreaterThanOrEqualTo(0m);
                result.Applied.Plus(result.Excess).Should().Be(payment);
                loan.OutstandingBalance.Amount.Should().BeGreaterThanOrEqualTo(0m);
                foreach (var installment in loan.Schedule.Installments)
                {
                    installment.PrincipalOutstanding.Amount.Should().BeGreaterThanOrEqualTo(0m);
                    installment.InterestOutstanding.Amount.Should().BeGreaterThanOrEqualTo(0m);
                }
            }

            return true;
        }));

    [Fact(DisplayName = "outstanding equals principal minus principal paid")]
    public void Outstanding_equals_principal_minus_principal_paid() =>
        Check.One(Tries, Prop.ForAll(Arb.From(Loans().Zip(Payments)), x =>
        {
            var ((principal, rate, term), payments) = x;
            var loan = Active(principal, rate, term);
            foreach (var payment in payments)
            {
                if (loan.State is LoanState.PaidInFull)
                {
                    break;
                }

                loan.ApplyPayment(new PaymentId(Guid.NewGuid()), payment, FirstDue);
                var principalPaid = Money.Zero(Euro);
                foreach (var installment in loan.Schedule.Installments)
                {
                    principalPaid = principalPaid.Plus(installment.PrincipalPaid);
                }

                loan.OutstandingBalance.Should().Be(principal.Minus(principalPaid));
            }

            return true;
        }));

    [Fact(DisplayName = "money addition is associative")]
    public void Money_addition_is_associative() =>
        Check.One(Tries, Prop.ForAll(Arb.From(from a in Longs from b in Longs from c in Longs select (a, b, c)), x =>
        {
            var a = Cents(x.Item1 / 4);
            var b = Cents(x.Item2 / 4);
            var c = Cents(x.Item3 / 4);
            a.Plus(b).Plus(c).Should().Be(a.Plus(b.Plus(c)));
            return true;
        }));
}
