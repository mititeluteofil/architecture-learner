using FluentAssertions;
using LoanServicing.Loans.Domain.Error;
using LoanServicing.Loans.Domain.Model;

namespace LoanServicing.Loans.Domain.Tests.Model;

public class LoanTest
{
    private static readonly DateOnly D1 = new(2025, 1, 1);
    private static readonly DateOnly D2 = new(2025, 2, 1);

    private static readonly Currency Euro = Currency.GetInstance("EUR");
    private static readonly Currency Usd = Currency.GetInstance("USD");

    private static Money Eur(string amount) =>
        new(decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture), Euro);

    private static Loan NewDraft() => Loan.Draft(LoanId.NewId(), new BorrowerId(Guid.NewGuid()), Eur("10"));

    private static Loan NewActive() => NewDraft().Activate(D1);

    public class Construction
    {
        [Fact(DisplayName = "loan cannot be created with a missing mandatory field")]
        public void Missing_mandatory_field()
        {
            var id = LoanId.NewId();
            var borrower = new BorrowerId(Guid.NewGuid());
            var noId = () => Loan.Draft(null!, borrower, Eur("10"));
            var noBorrower = () => Loan.Draft(id, null!, Eur("10"));
            var noPrincipal = () => Loan.Draft(id, borrower, null!);
            noId.Should().Throw<ArgumentNullException>().WithParameterName("id");
            noBorrower.Should().Throw<ArgumentNullException>().WithParameterName("borrower");
            noPrincipal.Should().Throw<ArgumentNullException>().WithParameterName("principal");
        }

        [Fact(DisplayName = "loan cannot be created with a zero or negative principal")]
        public void Non_positive_principal()
        {
            var id = LoanId.NewId();
            var borrower = new BorrowerId(Guid.NewGuid());
            var zero = () => Loan.Draft(id, borrower, Money.Zero(Euro));
            var negative = () => Loan.Draft(id, borrower, Eur("-1"));
            zero.Should().Throw<InvalidAmount>();
            negative.Should().Throw<InvalidAmount>();
        }

        [Fact(DisplayName = "a new loan is a draft with the balance equal to the principal")]
        public void Starts_as_draft()
        {
            var loan = NewDraft();
            loan.State.Should().Be(new LoanState.Draft());
            loan.OutstandingBalance.Should().Be(loan.Principal);
        }

        [Fact(DisplayName = "loans are equal by id only")]
        public void Equal_by_id()
        {
            var id = LoanId.NewId();
            var borrower = new BorrowerId(Guid.NewGuid());
            var a = Loan.Draft(id, borrower, Eur("10"));
            a.Should().Be(a.Activate(D1));
            a.GetHashCode().Should().Be(a.Activate(D1).GetHashCode());
            a.Should().NotBe(NewDraft());
        }
    }

    public class Activate
    {
        [Fact(DisplayName = "draft loan becomes active when activated")]
        public void Draft_becomes_active() =>
            NewDraft().Activate(D1).State.Should().Be(new LoanState.Active(D1));

        [Fact(DisplayName = "activation returns a new instance and leaves the original unchanged")]
        public void Immutable()
        {
            var original = NewDraft();
            var activated = original.Activate(D1);
            original.State.Should().Be(new LoanState.Draft());
            activated.Should().NotBeSameAs(original);
        }

        [Fact(DisplayName = "activation is rejected when loan is not in draft")]
        public void Rejected_when_not_draft()
        {
            var active = NewActive();
            var delinquent = active.MarkDelinquent(D2, 5);
            var paid = active.ApplyPayment(Eur("10"), D2);
            var closed = paid.Close(D2);
            foreach (var loan in new[] { active, delinquent, paid, closed })
            {
                var act = () => loan.Activate(D2);
                act.Should().Throw<IllegalTransition>();
            }
        }
    }

    public class ApplyPayment
    {
        [Fact(DisplayName = "payment reduces the outstanding balance by the payment amount")]
        public void Reduces_balance()
        {
            var loan = NewActive().ApplyPayment(Eur("4"), D2);
            loan.OutstandingBalance.Should().Be(Eur("6"));
            loan.State.Should().Be(new LoanState.Active(D1));
        }

        [Fact(DisplayName = "payment that clears the balance marks the loan paid in full")]
        public void Clears_balance()
        {
            var loan = NewActive().ApplyPayment(Eur("10"), D2);
            loan.State.Should().Be(new LoanState.PaidInFull(D2));
            loan.OutstandingBalance.Should().Be(Money.Zero(Euro));
        }

        [Fact(DisplayName = "payment larger than the outstanding balance is rejected")]
        public void Overpayment()
        {
            var act = () => NewActive().ApplyPayment(Eur("10.01"), D2);
            act.Should().Throw<InvalidAmount>();
        }

        [Fact(DisplayName = "zero or negative payment is rejected")]
        public void Non_positive_payment()
        {
            var loan = NewActive();
            var zero = () => loan.ApplyPayment(Money.Zero(Euro), D2);
            var negative = () => loan.ApplyPayment(Eur("-1"), D2);
            zero.Should().Throw<InvalidAmount>();
            negative.Should().Throw<InvalidAmount>();
        }

        [Fact(DisplayName = "payment in a different currency is rejected")]
        public void Other_currency()
        {
            var loan = NewActive();
            var act = () => loan.ApplyPayment(new Money(1m, Usd), D2);
            act.Should().Throw<CurrencyMismatch>();
        }

        [Fact(DisplayName = "payment is rejected when loan is draft, paid in full or closed")]
        public void Rejected_in_other_states()
        {
            var paid = NewActive().ApplyPayment(Eur("10"), D2);
            foreach (var loan in new[] { NewDraft(), paid, paid.Close(D2) })
            {
                var act = () => loan.ApplyPayment(Eur("1"), D2);
                act.Should().Throw<IllegalTransition>();
            }
        }

        [Fact(DisplayName = "payment on a delinquent loan is accepted and keeps it delinquent until cleared")]
        public void Delinquent_payment()
        {
            var delinquent = NewActive().MarkDelinquent(D2, 5);
            var partial = delinquent.ApplyPayment(Eur("3"), D2);
            partial.OutstandingBalance.Should().Be(Eur("7"));
            partial.State.Should().Be(new LoanState.Delinquent(D2, 5));
            delinquent.ApplyPayment(Eur("10"), D2).State.Should().Be(new LoanState.PaidInFull(D2));
        }
    }

    public class MarkDelinquent
    {
        [Fact(DisplayName = "active loan becomes delinquent with balance unchanged")]
        public void Active_becomes_delinquent()
        {
            var loan = NewActive().MarkDelinquent(D2, 30);
            loan.State.Should().Be(new LoanState.Delinquent(D2, 30));
            loan.OutstandingBalance.Should().Be(Eur("10"));
        }

        [Fact(DisplayName = "marking delinquent is rejected when loan is not active")]
        public void Rejected_when_not_active()
        {
            var delinquent = NewActive().MarkDelinquent(D2, 5);
            var paid = NewActive().ApplyPayment(Eur("10"), D2);
            foreach (var loan in new[] { NewDraft(), delinquent, paid, paid.Close(D2) })
            {
                var act = () => loan.MarkDelinquent(D2, 5);
                act.Should().Throw<IllegalTransition>();
            }
        }

        [Fact(DisplayName = "a delinquent loan can be cured back to active")]
        public void Cure()
        {
            NewActive().MarkDelinquent(D2, 5).Cure(D2).State.Should().Be(new LoanState.Active(D2));
            var act = () => NewActive().Cure(D2);
            act.Should().Throw<IllegalTransition>();
        }
    }

    public class Close
    {
        [Fact(DisplayName = "paid in full loan can be closed")]
        public void Paid_can_be_closed() =>
            NewActive().ApplyPayment(Eur("10"), D2).Close(D2).State.Should().Be(new LoanState.Closed(D2));

        [Fact(DisplayName = "closing is rejected while an outstanding balance remains")]
        public void Rejected_with_balance()
        {
            var active = () => NewActive().Close(D2);
            var delinquent = () => NewActive().MarkDelinquent(D2, 1).Close(D2);
            active.Should().Throw<IllegalTransition>();
            delinquent.Should().Throw<IllegalTransition>();
        }

        [Fact(DisplayName = "closing an already closed loan is rejected")]
        public void Rejected_when_closed()
        {
            var closed = NewActive().ApplyPayment(Eur("10"), D2).Close(D2);
            var act = () => closed.Close(D2);
            act.Should().Throw<IllegalTransition>();
        }
    }
}
