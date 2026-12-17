using FluentAssertions;
using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using LoanServicing.LoanDomain.Model;

namespace LoanServicing.LoanDomain.Tests.Model;

/// <summary>ADR-0012 properties, 1000 tries each.</summary>
public class LoanPropertyTests
{
    private static readonly Currency EUR = Currency.GetInstance("EUR");
    private static readonly DateOnly FIRST = new(2025, 1, 31);

    public sealed record LoanSpec(long Cents, int RateBasisPoints, int Months)
    {
        public Money Principal() => new(new decimal(Cents) / 100m, EUR);

        public Loan Originate() => Loan.Originate(
            LoanId.NewId(), new BorrowerId(Guid.NewGuid()), Principal(), new InterestRate(new decimal(RateBasisPoints) / 100m), new Term(Months), FIRST);
    }

    /// <summary>A list of payment amounts in cents, up to 30 of them.</summary>
    public sealed record Payments(IReadOnlyList<long> Cents);

    /// <summary>A raw amount in cents between 0 and 10^12 - 1.</summary>
    public sealed record RawCents(long Value);

    /// <summary>The same ranges as the jqwik providers, with the bounds mixed in and a shrinker towards the lower bound.</summary>
    public static class Generators
    {
        private const long TwelveDigits = 1_000_000_000_000L;

        public static Arbitrary<LoanSpec> Loans()
        {
            Gen<LoanSpec> gen =
                from cents in Ints(1, 1_000_000_000)
                from rate in Ints(0, 10_000)
                from months in Ints(1, 360)
                select new LoanSpec(cents, rate, months);
            return Arb.From(gen, spec => ShrinkLoan(spec));
        }

        public static Arbitrary<Payments> PaymentLists()
        {
            Gen<Payments> gen = Ints(1, 50_000_000).ListOf(30).Select(list => new Payments(list.Select(c => (long)c).ToList()));
            return Arb.From(gen, p => ShrinkPayments(p));
        }

        public static Arbitrary<RawCents> Cents()
        {
            // 0 to 10^12 - 1 does not fit an int: build it from two halves of 10^6 each.
            Gen<long> half = Ints(0, 999_999).Select(i => (long)i);
            Gen<RawCents> gen = Gen.Frequency(
                (1, Gen.Constant(new RawCents(0))),
                (1, Gen.Constant(new RawCents(TwelveDigits - 1))),
                (8, half.Zip(half, (hi, lo) => new RawCents((hi * 1_000_000L) + lo))));
            return Arb.From(gen, c => ShrinkLong(c.Value, 0).Select(v => new RawCents(v)));
        }

        private static Gen<int> Ints(int min, int max) =>
            Gen.Frequency((1, Gen.Constant(min)), (1, Gen.Constant(max)), (8, Gen.Choose(min, max)));

        private static IEnumerable<LoanSpec> ShrinkLoan(LoanSpec s)
        {
            foreach (long c in ShrinkLong(s.Cents, 1)) yield return s with { Cents = c };
            foreach (long r in ShrinkLong(s.RateBasisPoints, 0)) yield return s with { RateBasisPoints = (int)r };
            foreach (long m in ShrinkLong(s.Months, 1)) yield return s with { Months = (int)m };
        }

        private static IEnumerable<Payments> ShrinkPayments(Payments p)
        {
            for (int i = 0; i < p.Cents.Count; i++)
            {
                yield return new Payments(p.Cents.Where((_, idx) => idx != i).ToList());
            }

            for (int i = 0; i < p.Cents.Count; i++)
            {
                foreach (long smaller in ShrinkLong(p.Cents[i], 1))
                {
                    var copy = p.Cents.ToList();
                    copy[i] = smaller;
                    yield return new Payments(copy);
                }
            }
        }

        private static IEnumerable<long> ShrinkLong(long value, long min)
        {
            if (value <= min)
            {
                yield break;
            }

            yield return min;
            for (long d = (value - min) / 2; d > 0; d /= 2)
            {
                yield return value - d;
            }
        }
    }

    private static Money CentsOf(long cents) => new(new decimal(cents) / 100m, EUR);

    [Property(MaxTest = 1000, Arbitrary = [typeof(Generators)])]
    public void schedule_principal_sums_exactly_to_loan_principal(LoanSpec spec)
    {
        Loan loan = spec.Originate();
        decimal sum = loan.Schedule.Installments.Sum(i => i.PrincipalDue.Amount);
        sum.Should().Be(spec.Principal().Amount);
        loan.Schedule.Installments.Should().HaveCount(spec.Months);
    }

    [Property(MaxTest = 1000, Arbitrary = [typeof(Generators)])]
    public void payments_never_make_any_balance_negative(LoanSpec spec, Payments payments)
    {
        Loan loan = spec.Originate();
        loan.Activate(FIRST);
        foreach (long c in payments.Cents)
        {
            if (loan.State is not Active)
            {
                break;
            }

            Money amount = CentsOf(c);
            Money due = loan.Schedule.TotalOutstanding();
            PaymentApplication result = loan.ApplyPayment(PaymentId.NewId(), amount, FIRST);
            result.Applied.Plus(result.Excess).Should().Be(amount);
            result.Applied.CompareTo(due).Should().BeLessThanOrEqualTo(0);
            loan.Schedule.TotalOutstanding().Should().Be(due.Minus(result.Applied));
            foreach (Installment i in loan.Schedule.Installments)
            {
                i.PrincipalOutstanding().Amount.Should().BeGreaterThanOrEqualTo(0m);
                i.InterestOutstanding().Amount.Should().BeGreaterThanOrEqualTo(0m);
            }

            loan.Outstanding.Amount.Should().BeGreaterThanOrEqualTo(0m);
        }
    }

    [Property(MaxTest = 1000, Arbitrary = [typeof(Generators)])]
    public void outstanding_equals_principal_minus_principal_paid(LoanSpec spec, Payments payments)
    {
        Loan loan = spec.Originate();
        loan.Activate(FIRST);
        Money principalPaid = Money.Zero(EUR);
        foreach (long c in payments.Cents)
        {
            if (loan.State is not Active)
            {
                break;
            }

            PaymentApplication result = loan.ApplyPayment(PaymentId.NewId(), CentsOf(c), FIRST);
            foreach (InstallmentAllocation line in result.Lines)
            {
                principalPaid = principalPaid.Plus(line.Principal);
            }

            loan.Outstanding.Should().Be(loan.Principal.Minus(principalPaid));
        }
    }

    [Property(MaxTest = 1000, Arbitrary = [typeof(Generators)])]
    public void money_addition_is_associative(RawCents a, RawCents b, RawCents c)
    {
        Money x = CentsOf(a.Value);
        Money y = CentsOf(b.Value);
        Money z = CentsOf(c.Value);
        x.Plus(y).Plus(z).Should().Be(x.Plus(y.Plus(z)));
    }
}
