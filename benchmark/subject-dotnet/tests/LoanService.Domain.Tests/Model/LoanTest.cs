using FluentAssertions;
using LoanServicing.LoanService.Domain.Error;
using LoanServicing.LoanService.Domain.Model;

namespace LoanServicing.LoanService.Domain.Tests.Model;

public class LoanTest
{
    private static readonly Currency EurCcy = Currency.Of("EUR");
    private static readonly Currency UsdCcy = Currency.Of("USD");
    private static readonly DateOnly D1 = new(2025, 1, 10);
    private static readonly DateOnly D2 = new(2025, 2, 10);

    private static Money Eur(string amount) =>
        new(decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture), EurCcy);

    private static Loan NewDraft() => Loan.Draft(LoanId.NewId(), new BorrowerId(Guid.NewGuid()), Eur("100.00"));

    private static Loan NewActive() => NewDraft().Activate(D1);

    private static Loan NewDelinquent() => NewActive().MarkDelinquent(D2, 30);

    private static Loan NewPaidInFull() => NewActive().ApplyPayment(Eur("100.00"), D2);

    private static Loan NewClosed() => NewPaidInFull().Close(D2);

    public class Construction
    {
        private readonly LoanId _id = LoanId.NewId();
        private readonly BorrowerId _borrower = new(Guid.NewGuid());

        [Fact]
        public void loan_cannot_be_created_with_a_missing_mandatory_field()
        {
            var a = () => Loan.Draft(null!, _borrower, Eur("10"));
            a.Should().Throw<ArgumentNullException>().WithParameterName("id");
            var b = () => Loan.Draft(_id, null!, Eur("10"));
            b.Should().Throw<ArgumentNullException>().WithParameterName("borrower");
            var c = () => Loan.Draft(_id, _borrower, null!);
            c.Should().Throw<ArgumentNullException>().WithParameterName("principal");
        }

        [Fact]
        public void loan_cannot_be_created_with_a_non_positive_principal()
        {
            var zero = () => Loan.Draft(_id, _borrower, Eur("0"));
            zero.Should().Throw<InvalidAmount>();
            var negative = () => Loan.Draft(_id, _borrower, Eur("-1"));
            negative.Should().Throw<InvalidAmount>();
        }

        [Fact]
        public void a_draft_starts_with_outstanding_equal_to_principal()
        {
            var loan = Loan.Draft(_id, _borrower, Eur("10"));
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
            var a = Loan.Draft(_id, _borrower, Eur("10"));
            var b = Loan.Draft(_id, new BorrowerId(Guid.NewGuid()), Eur("99")).Activate(D1);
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
            NewDraft().Activate(D1).State.Should().Be(new Active(D1));
        }

        [Fact]
        public void activation_returns_a_new_instance_and_leaves_the_original_unchanged()
        {
            var original = NewDraft();
            var activated = original.Activate(D1);
            activated.Should().NotBeSameAs(original);
            original.State.Should().Be(new Draft());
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
            var paid = NewActive().ApplyPayment(Eur("30.50"), D2);
            paid.Outstanding.Should().Be(Eur("69.50"));
            paid.Principal.Should().Be(Eur("100"));
            paid.State.Should().Be(new Active(D1));
        }

        [Fact]
        public void payment_leaves_the_original_unchanged()
        {
            var original = NewActive();
            original.ApplyPayment(Eur("30"), D2);
            original.Outstanding.Should().Be(Eur("100"));
        }

        [Fact]
        public void payment_that_clears_the_balance_marks_the_loan_paid_in_full()
        {
            var paid = NewPaidInFull();
            paid.State.Should().Be(new PaidInFull(D2));
            paid.Outstanding.IsZero.Should().BeTrue();
        }

        [Fact]
        public void payment_larger_than_the_outstanding_balance_is_rejected()
        {
            var act = () => NewActive().ApplyPayment(Eur("100.01"), D2);
            act.Should().Throw<InvalidAmount>();
        }

        [Fact]
        public void zero_or_negative_payment_is_rejected()
        {
            var zero = () => NewActive().ApplyPayment(Eur("0"), D2);
            zero.Should().Throw<InvalidAmount>();
            var negative = () => NewActive().ApplyPayment(Eur("-5"), D2);
            negative.Should().Throw<InvalidAmount>();
        }

        [Fact]
        public void payment_in_a_different_currency_is_rejected()
        {
            var usd = new Money(10m, UsdCcy);
            var act = () => NewActive().ApplyPayment(usd, D2);
            act.Should().Throw<CurrencyMismatch>();
        }

        [Fact]
        public void payment_is_rejected_when_loan_is_draft_paid_in_full_or_closed()
        {
            foreach (var loan in new[] { NewDraft(), NewPaidInFull(), NewClosed() })
            {
                var act = () => loan.ApplyPayment(Eur("1"), D2);
                act.Should().Throw<IllegalTransition>();
            }
        }

        [Fact]
        public void payment_on_a_delinquent_loan_is_accepted()
        {
            var partial = NewDelinquent().ApplyPayment(Eur("40"), D2);
            partial.Outstanding.Should().Be(Eur("60"));
            partial.State.Should().Be(new Delinquent(D2, 30));

            var cleared = NewDelinquent().ApplyPayment(Eur("100"), D2);
            cleared.State.Should().Be(new PaidInFull(D2));
        }

        [Fact]
        public void payment_is_rejected_when_dated_before_the_state_date()
        {
            var act = () => NewActive().ApplyPayment(Eur("1"), D1.AddDays(-1));
            act.Should().Throw<ArgumentException>();
        }
    }

    public class MarkDelinquent
    {
        [Fact]
        public void active_loan_becomes_delinquent()
        {
            var loan = NewActive().MarkDelinquent(D2, 15);
            loan.State.Should().Be(new Delinquent(D2, 15));
            loan.Outstanding.Should().Be(Eur("100"));
        }

        [Fact]
        public void marking_delinquent_is_rejected_when_loan_is_not_active()
        {
            foreach (var loan in new[] { NewDraft(), NewDelinquent(), NewPaidInFull(), NewClosed() })
            {
                var act = () => loan.MarkDelinquent(D2, 5);
                act.Should().Throw<IllegalTransition>();
            }
        }

        [Fact]
        public void days_past_due_must_be_positive()
        {
            var act = () => NewActive().MarkDelinquent(D2, 0);
            act.Should().Throw<ArgumentException>();
        }

        [Fact]
        public void before_active_date_is_rejected()
        {
            var act = () => NewActive().MarkDelinquent(D1.AddDays(-1), 5);
            act.Should().Throw<ArgumentException>();
        }
    }

    public class Cure
    {
        [Fact]
        public void delinquent_becomes_active()
        {
            NewDelinquent().Cure(D2).State.Should().Be(new Active(D2));
        }

        [Fact]
        public void cure_rejected_unless_delinquent()
        {
            foreach (var loan in new[] { NewDraft(), NewActive(), NewPaidInFull(), NewClosed() })
            {
                var act = () => loan.Cure(D2);
                act.Should().Throw<IllegalTransition>();
            }
        }
    }

    public class Close
    {
        [Fact]
        public void paid_in_full_loan_can_be_closed()
        {
            NewPaidInFull().Close(D2).State.Should().Be(new Closed(D2));
        }

        [Fact]
        public void closing_is_rejected_while_an_outstanding_balance_remains()
        {
            var active = () => NewActive().Close(D2);
            active.Should().Throw<IllegalTransition>();
            var delinquent = () => NewDelinquent().Close(D2);
            delinquent.Should().Throw<IllegalTransition>();
        }

        [Fact]
        public void closing_draft_or_closed_is_rejected()
        {
            var draft = () => NewDraft().Close(D2);
            draft.Should().Throw<IllegalTransition>();
            var closed = () => NewClosed().Close(D2);
            closed.Should().Throw<IllegalTransition>();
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
