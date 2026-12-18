using System.Globalization;
using FluentAssertions;
using LoanServicing.LoanService.Domain.Error;
using LoanServicing.LoanService.Domain.Model;
using LoanServicing.LoanService.Domain.Service;

namespace LoanServicing.LoanService.Domain.Tests.Model;

public class LoanTest
{
    private static readonly Currency EurCcy = Currency.Of("EUR");
    private static readonly Currency UsdCcy = Currency.Of("USD");
    private static readonly DateOnly D1 = new(2025, 1, 10);
    private static readonly DateOnly D2 = new(2025, 2, 10);

    /// <summary>Well past the first due date (D2) plus the 30-day threshold.</summary>
    private static readonly DateOnly Late = new(2025, 3, 20);

    private static readonly InterestRate NoInterest = new(0m);
    private static readonly Term FourMonths = new(4);

    private static Money Eur(string amount) => new(decimal.Parse(amount, CultureInfo.InvariantCulture), EurCcy);

    private static PaymentId Pid() => new(Guid.NewGuid());

    /// <summary>100.00 EUR at 0% over 4 months, first due D2: four installments of 25.00.</summary>
    private static Loan NewDraft() =>
        Loan.Originate(LoanId.NewId(), new BorrowerId(Guid.NewGuid()), Eur("100.00"), NoInterest, FourMonths, D2);

    private static Loan NewActive()
    {
        var loan = NewDraft();
        loan.Activate(D1);
        return loan;
    }

    private static Loan NewDelinquent()
    {
        var loan = NewActive();
        loan.EvaluateDelinquency(Late, DelinquencyPolicy.Standard());
        return loan;
    }

    private static Loan NewPaidInFull()
    {
        var loan = NewActive();
        loan.ApplyPayment(Pid(), Eur("100.00"), D2);
        return loan;
    }

    private static Loan NewClosed()
    {
        var loan = NewPaidInFull();
        loan.Close(D2);
        return loan;
    }

    public class Construction
    {
        private readonly LoanId _id = LoanId.NewId();
        private readonly BorrowerId _borrower = new(Guid.NewGuid());

        [Fact]
        public void loan_cannot_be_created_with_a_missing_mandatory_field()
        {
            var a = () => Loan.Originate(null!, _borrower, Eur("10"), NoInterest, FourMonths, D2);
            a.Should().Throw<ArgumentNullException>().WithParameterName("id");
            var b = () => Loan.Originate(_id, null!, Eur("10"), NoInterest, FourMonths, D2);
            b.Should().Throw<ArgumentNullException>().WithParameterName("borrower");
            var c = () => Loan.Originate(_id, _borrower, null!, NoInterest, FourMonths, D2);
            c.Should().Throw<ArgumentNullException>().WithParameterName("principal");
        }

        [Fact]
        public void loan_cannot_be_created_with_a_non_positive_principal()
        {
            var zero = () => Loan.Originate(_id, _borrower, Eur("0"), NoInterest, FourMonths, D2);
            zero.Should().Throw<InvalidAmount>();
            var negative = () => Loan.Originate(_id, _borrower, Eur("-1"), NoInterest, FourMonths, D2);
            negative.Should().Throw<InvalidAmount>();
        }

        [Fact]
        public void a_draft_starts_with_outstanding_equal_to_principal()
        {
            var loan = Loan.Originate(_id, _borrower, Eur("10"), NoInterest, FourMonths, D2);
            loan.Outstanding.Should().Be(loan.Principal);
            loan.Id.Should().Be(_id);
            loan.Borrower.Should().Be(_borrower);
        }

        [Fact]
        public void a_new_loan_is_always_a_draft()
        {
            NewDraft().State.Should().Be(new Draft());
        }

        [Fact]
        public void loans_are_equal_by_id_only()
        {
            var a = Loan.Originate(_id, _borrower, Eur("10"), NoInterest, FourMonths, D2);
            var b = Loan.Originate(_id, new BorrowerId(Guid.NewGuid()), Eur("99"), NoInterest, FourMonths, D2);
            b.Activate(D1);
            a.Should().Be(b);
            a.GetHashCode().Should().Be(b.GetHashCode());
            a.Should().NotBe(NewDraft());
            a.Equals(null).Should().BeFalse();
        }
    }

    public class Activate
    {
        [Fact]
        public void draft_loan_becomes_active_when_activated()
        {
            var loan = NewDraft();
            loan.Activate(D1);
            loan.State.Should().Be(new Active(D1));
        }

        [Fact]
        public void activation_changes_the_loan_in_place()
        {
            var loan = NewDraft();
            loan.Activate(D1);
            loan.State.Should().Be(new Active(D1));
        }

        [Fact]
        public void activation_is_rejected_when_loan_is_not_in_draft()
        {
            foreach (var loan in new[] { NewActive(), NewDelinquent(), NewPaidInFull(), NewClosed() })
            {
                var act = () => loan.Activate(D2);
                act.Should().Throw<IllegalTransition>();
            }
        }

        [Fact]
        public void activation_with_null_date_is_rejected()
        {
            // DateOnly is a non-nullable value type: a null date cannot be passed.
            typeof(Loan).GetMethod(nameof(Loan.Activate))!.GetParameters()[0].ParameterType.Should().Be(typeof(DateOnly));
        }
    }

    public class ApplyPayment
    {
        [Fact]
        public void payment_reduces_the_outstanding_balance_by_the_payment_amount()
        {
            var paid = NewActive();
            paid.ApplyPayment(Pid(), Eur("30.50"), D2);
            paid.Outstanding.Should().Be(Eur("69.50"));
            paid.Principal.Should().Be(Eur("100"));
            paid.State.Should().Be(new Active(D1));
        }

        [Fact]
        public void payment_changes_the_loan_in_place()
        {
            var loan = NewActive();
            loan.ApplyPayment(Pid(), Eur("30"), D2);
            loan.Outstanding.Should().Be(Eur("70"));
        }

        [Fact]
        public void payment_that_clears_the_balance_marks_the_loan_paid_in_full()
        {
            var paid = NewPaidInFull();
            paid.State.Should().Be(new PaidInFull(D2));
            paid.Outstanding.IsZero.Should().BeTrue();
        }

        [Fact]
        public void payment_larger_than_the_outstanding_balance_returns_the_surplus_as_excess()
        {
            var loan = NewActive();
            var result = loan.ApplyPayment(Pid(), Eur("100.01"), D2);
            result.Excess.Should().Be(Eur("0.01"));
            result.Applied.Should().Be(Eur("100.00"));
            loan.State.Should().Be(new PaidInFull(D2));
        }

        [Fact]
        public void zero_or_negative_payment_is_rejected()
        {
            var zero = () => NewActive().ApplyPayment(Pid(), Eur("0"), D2);
            zero.Should().Throw<InvalidAmount>();
            var negative = () => NewActive().ApplyPayment(Pid(), Eur("-5"), D2);
            negative.Should().Throw<InvalidAmount>();
        }

        [Fact]
        public void payment_in_a_different_currency_is_rejected()
        {
            var usd = new Money(10m, UsdCcy);
            var act = () => NewActive().ApplyPayment(Pid(), usd, D2);
            act.Should().Throw<CurrencyMismatch>();
        }

        [Fact]
        public void payment_is_rejected_when_loan_is_draft_paid_in_full_or_closed()
        {
            foreach (var loan in new[] { NewDraft(), NewPaidInFull(), NewClosed() })
            {
                var act = () => loan.ApplyPayment(Pid(), Eur("1"), D2);
                act.Should().Throw<IllegalTransition>();
            }
        }

        [Fact]
        public void payment_on_a_delinquent_loan_is_accepted()
        {
            var partial = NewDelinquent();
            var before = partial.State;
            partial.ApplyPayment(Pid(), Eur("40"), Late);
            partial.Outstanding.Should().Be(Eur("60"));
            partial.State.Should().Be(before);

            var cleared = NewDelinquent();
            cleared.ApplyPayment(Pid(), Eur("100"), Late);
            cleared.State.Should().Be(new PaidInFull(Late));
        }

        [Fact]
        public void payment_is_rejected_when_dated_before_the_state_date()
        {
            var act = () => NewActive().ApplyPayment(Pid(), Eur("1"), D1.AddDays(-1));
            act.Should().Throw<ArgumentException>();
        }
    }

    public class EvaluateDelinquency
    {
        [Fact]
        public void active_loan_becomes_delinquent()
        {
            var loan = NewDelinquent();
            loan.State.Should().Be(new Delinquent(Late, 38));
            loan.Outstanding.Should().Be(Eur("100"));
        }

        [Fact]
        public void other_states_are_left_alone()
        {
            foreach (var loan in new[] { NewDraft(), NewPaidInFull(), NewClosed() })
            {
                var before = loan.State;
                loan.EvaluateDelinquency(Late, DelinquencyPolicy.Standard());
                loan.State.Should().Be(before);
            }
        }

        [Fact]
        public void before_active_date_is_rejected()
        {
            var act = () => NewActive().EvaluateDelinquency(D1.AddDays(-1), DelinquencyPolicy.Standard());
            act.Should().Throw<ArgumentException>();
        }

        [Fact]
        public void delinquent_becomes_active()
        {
            var loan = NewDelinquent();
            loan.EvaluateDelinquency(Late, new DelinquencyPolicy(1000));
            loan.State.Should().Be(new Active(Late));
        }
    }

    public class Close
    {
        [Fact]
        public void paid_in_full_loan_can_be_closed()
        {
            var loan = NewPaidInFull();
            loan.Close(D2);
            loan.State.Should().Be(new Closed(D2));
        }

        [Fact]
        public void closing_is_rejected_while_an_outstanding_balance_remains()
        {
            var a = () => NewActive().Close(D2);
            a.Should().Throw<IllegalTransition>();
            var b = () => NewDelinquent().Close(D2);
            b.Should().Throw<IllegalTransition>();
        }

        [Fact]
        public void closing_draft_or_closed_is_rejected()
        {
            var a = () => NewDraft().Close(D2);
            a.Should().Throw<IllegalTransition>();
            var b = () => NewClosed().Close(D2);
            b.Should().Throw<IllegalTransition>();
        }
    }

    [Fact]
    public void illegal_transition_reports_from_and_to()
    {
        var act = () => NewDraft().Close(D1);
        var e = act.Should().Throw<IllegalTransition>().Which;
        e.From.Should().Be("Draft");
        e.To.Should().Be("Closed");
    }
}
