using FluentAssertions;
using LoanServicing.Loans.Domain.Error;
using LoanServicing.Loans.Domain.Model;

namespace LoanServicing.Loans.Domain.Tests.Model;

public class LoanTest
{
    private static readonly DateOnly D1 = new(2025, 1, 1);
    private static readonly DateOnly D2 = new(2025, 2, 1);
    private static readonly InterestRate NoInterest = new(0m);
    private static readonly Term OneMonth = new(1);

    private static readonly Currency Euro = Currency.GetInstance("EUR");
    private static readonly Currency Usd = Currency.GetInstance("USD");

    private static Money Eur(string amount) =>
        new(decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture), Euro);

    private static PaymentId Payment() => new(Guid.NewGuid());

    private static Loan Draft() =>
        Loan.Originate(LoanId.NewId(), new BorrowerId(Guid.NewGuid()), Eur("10"), NoInterest, OneMonth, D2);

    private static Loan Active()
    {
        var loan = Draft();
        loan.Activate(D1);
        return loan;
    }

    private static Loan Delinquent()
    {
        var loan = Active();
        loan.MarkDelinquent(D2, 5);
        return loan;
    }

    private static Loan Paid()
    {
        var loan = Active();
        loan.ApplyPayment(Payment(), Eur("10"), D2);
        return loan;
    }

    private static Loan Closed()
    {
        var loan = Paid();
        loan.Close(D2);
        return loan;
    }

    public class Construction
    {
        [Fact(DisplayName = "loan cannot be created with a missing mandatory field")]
        public void Missing_mandatory_field()
        {
            var id = LoanId.NewId();
            var borrower = new BorrowerId(Guid.NewGuid());
            var noId = () => Loan.Originate(null!, borrower, Eur("10"), NoInterest, OneMonth, D2);
            var noBorrower = () => Loan.Originate(id, null!, Eur("10"), NoInterest, OneMonth, D2);
            var noPrincipal = () => Loan.Originate(id, borrower, null!, NoInterest, OneMonth, D2);
            noId.Should().Throw<ArgumentNullException>().WithParameterName("id");
            noBorrower.Should().Throw<ArgumentNullException>().WithParameterName("borrower");
            noPrincipal.Should().Throw<ArgumentNullException>().WithParameterName("principal");
        }

        [Fact(DisplayName = "loan cannot be created with a zero or negative principal")]
        public void Non_positive_principal()
        {
            var id = LoanId.NewId();
            var borrower = new BorrowerId(Guid.NewGuid());
            var zero = () => Loan.Originate(id, borrower, Money.Zero(Euro), NoInterest, OneMonth, D2);
            var negative = () => Loan.Originate(id, borrower, Eur("-1"), NoInterest, OneMonth, D2);
            zero.Should().Throw<InvalidAmount>();
            negative.Should().Throw<InvalidAmount>();
        }

        [Fact(DisplayName = "a new loan is a draft with the balance equal to the principal")]
        public void Starts_as_draft()
        {
            var loan = Draft();
            loan.State.Should().Be(new LoanState.Draft());
            loan.OutstandingBalance.Should().Be(loan.Principal);
        }

        [Fact(DisplayName = "loans are equal by id only")]
        public void Equal_by_id()
        {
            var id = LoanId.NewId();
            var borrower = new BorrowerId(Guid.NewGuid());
            var a = Loan.Originate(id, borrower, Eur("10"), NoInterest, OneMonth, D2);
            var b = Loan.Originate(id, borrower, Eur("10"), NoInterest, OneMonth, D2);
            b.Activate(D1);
            a.Should().Be(b);
            a.GetHashCode().Should().Be(b.GetHashCode());
            a.Should().NotBe(Draft());
        }
    }

    public class Activate
    {
        [Fact(DisplayName = "draft loan becomes active when activated")]
        public void Draft_becomes_active() => Active().State.Should().Be(new LoanState.Active(D1));

        [Fact(DisplayName = "activation changes the loan in place")]
        public void Mutates_in_place()
        {
            var loan = Draft();
            loan.Activate(D1);
            loan.State.Should().Be(new LoanState.Active(D1));
        }

        [Fact(DisplayName = "activation is rejected when loan is not in draft")]
        public void Rejected_when_not_draft()
        {
            foreach (var loan in new[] { Active(), Delinquent(), Paid(), Closed() })
            {
                var act = () => loan.Activate(D2);
                act.Should().Throw<IllegalTransition>();
            }
        }
    }

    public class ApplyPayment
    {
        private static Loan TwelveMonths()
        {
            var loan = Loan.Originate(LoanId.NewId(), new BorrowerId(Guid.NewGuid()), Eur("12"), NoInterest,
                new Term(12), D2);
            loan.Activate(D1);
            return loan;
        }

        [Fact(DisplayName = "payment reduces the outstanding balance by the payment amount")]
        public void Reduces_balance()
        {
            var loan = TwelveMonths();
            var result = loan.ApplyPayment(Payment(), Eur("4"), D2);
            result.Applied.Should().Be(Eur("4"));
            result.Excess.Should().Be(Money.Zero(Euro));
            loan.OutstandingBalance.Should().Be(Eur("8"));
            loan.State.Should().Be(new LoanState.Active(D1));
        }

        [Fact(DisplayName = "payment that clears the balance marks the loan paid in full")]
        public void Clears_balance()
        {
            var loan = Paid();
            loan.State.Should().Be(new LoanState.PaidInFull(D2));
            loan.OutstandingBalance.Should().Be(Money.Zero(Euro));
        }

        [Fact(DisplayName = "payment larger than the outstanding balance returns the rest as excess (ADR-0026)")]
        public void Overpayment()
        {
            var loan = Active();
            var result = loan.ApplyPayment(Payment(), Eur("10.01"), D2);
            result.Applied.Should().Be(Eur("10"));
            result.Excess.Should().Be(Eur("0.01"));
            loan.State.Should().Be(new LoanState.PaidInFull(D2));
        }

        [Fact(DisplayName = "zero or negative payment is rejected")]
        public void Non_positive_payment()
        {
            var loan = Active();
            var zero = () => loan.ApplyPayment(Payment(), Money.Zero(Euro), D2);
            var negative = () => loan.ApplyPayment(Payment(), Eur("-1"), D2);
            zero.Should().Throw<InvalidAmount>();
            negative.Should().Throw<InvalidAmount>();
        }

        [Fact(DisplayName = "payment in a different currency is rejected")]
        public void Other_currency()
        {
            var loan = Active();
            var act = () => loan.ApplyPayment(Payment(), new Money(1m, Usd), D2);
            act.Should().Throw<CurrencyMismatch>();
        }

        [Fact(DisplayName = "payment is rejected when loan is draft, paid in full or closed")]
        public void Rejected_in_other_states()
        {
            foreach (var loan in new[] { Draft(), Paid(), Closed() })
            {
                var act = () => loan.ApplyPayment(Payment(), Eur("1"), D2);
                act.Should().Throw<IllegalTransition>();
            }
        }

        [Fact(DisplayName = "payment on a delinquent loan is accepted and keeps it delinquent until cleared")]
        public void Delinquent_payment()
        {
            var partial = Delinquent();
            partial.ApplyPayment(Payment(), Eur("3"), D2);
            partial.OutstandingBalance.Should().Be(Eur("7"));
            partial.State.Should().Be(new LoanState.Delinquent(D2, 5));

            var full = Delinquent();
            full.ApplyPayment(Payment(), Eur("10"), D2);
            full.State.Should().Be(new LoanState.PaidInFull(D2));
        }
    }

    public class MarkDelinquent
    {
        [Fact(DisplayName = "active loan becomes delinquent with balance unchanged")]
        public void Active_becomes_delinquent()
        {
            var loan = Active();
            loan.MarkDelinquent(D2, 30);
            loan.State.Should().Be(new LoanState.Delinquent(D2, 30));
            loan.OutstandingBalance.Should().Be(Eur("10"));
        }

        [Fact(DisplayName = "marking delinquent is rejected when loan is not active")]
        public void Rejected_when_not_active()
        {
            foreach (var loan in new[] { Draft(), Delinquent(), Paid(), Closed() })
            {
                var act = () => loan.MarkDelinquent(D2, 5);
                act.Should().Throw<IllegalTransition>();
            }
        }

        [Fact(DisplayName = "a delinquent loan can be cured back to active")]
        public void Cure()
        {
            var loan = Delinquent();
            loan.Cure(D2);
            loan.State.Should().Be(new LoanState.Active(D2));
            var act = () => Active().Cure(D2);
            act.Should().Throw<IllegalTransition>();
        }
    }

    public class Close
    {
        [Fact(DisplayName = "paid in full loan can be closed")]
        public void Paid_can_be_closed() => Closed().State.Should().Be(new LoanState.Closed(D2));

        [Fact(DisplayName = "closing is rejected while an outstanding balance remains")]
        public void Rejected_with_balance()
        {
            var active = () => Active().Close(D2);
            var delinquent = () => Delinquent().Close(D2);
            active.Should().Throw<IllegalTransition>();
            delinquent.Should().Throw<IllegalTransition>();
        }

        [Fact(DisplayName = "closing an already closed loan is rejected")]
        public void Rejected_when_closed()
        {
            var act = () => Closed().Close(D2);
            act.Should().Throw<IllegalTransition>();
        }
    }
}
