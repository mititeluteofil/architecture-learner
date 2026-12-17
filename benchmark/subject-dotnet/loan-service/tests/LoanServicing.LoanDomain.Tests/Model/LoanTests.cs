using System.Globalization;
using FluentAssertions;
using LoanServicing.LoanDomain.Error;
using LoanServicing.LoanDomain.Model;

namespace LoanServicing.LoanDomain.Tests.Model;

public class LoanTests
{
    private static readonly Currency EUR = Currency.GetInstance("EUR");
    private static readonly DateOnly D1 = new(2025, 1, 10);
    private static readonly DateOnly D2 = new(2025, 2, 10);

    private static Money Eur(string v) => new(decimal.Parse(v, NumberStyles.Float, CultureInfo.InvariantCulture), EUR);

    private static Loan NewDraft() => Loan.Draft(LoanId.NewId(), new BorrowerId(Guid.NewGuid()), Eur("100.00"));

    [Fact]
    public void draft_holds_mandatory_fields()
    {
        LoanId id = LoanId.NewId();
        var b = new BorrowerId(Guid.NewGuid());
        Loan loan = Loan.Draft(id, b, Eur("100"));
        loan.Id.Should().Be(id);
        loan.Borrower.Should().Be(b);
        loan.Principal.Should().Be(Eur("100.00"));
        loan.Outstanding.Should().Be(Eur("100.00"));
        loan.State.Should().Be(new Draft());
    }

    [Fact]
    public void draft_rejects_missing_fields_and_zero_principal()
    {
        var b = new BorrowerId(Guid.NewGuid());
        Action noId = () => Loan.Draft(null!, b, Eur("1"));
        Action noBorrower = () => Loan.Draft(LoanId.NewId(), null!, Eur("1"));
        Action noPrincipal = () => Loan.Draft(LoanId.NewId(), b, null!);
        Action zero = () => Loan.Draft(LoanId.NewId(), b, Money.Zero(EUR));
        noId.Should().Throw<ArgumentNullException>();
        noBorrower.Should().Throw<ArgumentNullException>();
        noPrincipal.Should().Throw<ArgumentNullException>();
        zero.Should().Throw<InvalidAmount>();
    }

    [Fact]
    public void commands_return_new_instances_and_leave_original_untouched()
    {
        Loan draft = NewDraft();
        Loan active = draft.Activate(D1);
        active.Should().NotBeSameAs(draft);
        draft.State.Should().Be(new Draft());
        active.State.Should().Be(new Active(D1));
    }

    [Fact]
    public void equality_is_by_id()
    {
        Loan draft = NewDraft();
        draft.Activate(D1).Should().Be(draft);
        draft.Activate(D1).GetHashCode().Should().Be(draft.GetHashCode());
        NewDraft().Should().NotBe(draft);
    }

    [Fact]
    public void part_payment_keeps_active()
    {
        Loan loan = NewDraft().Activate(D1).ApplyPayment(Eur("40.00"), D2);
        loan.State.Should().Be(new Active(D1));
        loan.Outstanding.Should().Be(Eur("60.00"));
    }

    [Fact]
    public void full_payment_moves_to_paid_in_full()
    {
        Loan loan = NewDraft().Activate(D1).ApplyPayment(Eur("100.00"), D2);
        loan.State.Should().Be(new PaidInFull(D2));
        loan.Outstanding.IsZero().Should().BeTrue();
    }

    [Fact]
    public void payments_accumulate()
    {
        Loan loan = NewDraft().Activate(D1).ApplyPayment(Eur("40"), D1).ApplyPayment(Eur("60"), D2);
        loan.State.Should().Be(new PaidInFull(D2));
    }

    [Fact]
    public void zero_and_over_payments_are_invalid_amount()
    {
        Loan active = NewDraft().Activate(D1);
        Action zero = () => active.ApplyPayment(Money.Zero(EUR), D2);
        Action over = () => active.ApplyPayment(Eur("100.01"), D2);
        zero.Should().Throw<InvalidAmount>().WithMessage("Payment must be positive");
        over.Should().Throw<InvalidAmount>().WithMessage("Payment 100.01 exceeds outstanding 100.00");
    }

    [Fact]
    public void payment_in_other_currency_is_currency_mismatch()
    {
        Loan active = NewDraft().Activate(D1);
        var usd = new Money(1m, Currency.GetInstance("USD"));
        Action act = () => active.ApplyPayment(usd, D2);
        act.Should().Throw<CurrencyMismatch>();
    }

    [Fact]
    public void part_payment_on_delinquent_stays_delinquent_until_cured()
    {
        Loan delinquent = NewDraft().Activate(D1).MarkDelinquent(D2, 5);
        Loan paid = delinquent.ApplyPayment(Eur("10"), D2);
        paid.State.Should().Be(new Delinquent(D2, 5));
        paid.Cure(D2).State.Should().Be(new Active(D2));
    }

    [Fact]
    public void full_payment_on_delinquent_moves_to_paid_in_full()
    {
        Loan loan = NewDraft().Activate(D1).MarkDelinquent(D2, 5).ApplyPayment(Eur("100"), D2);
        loan.State.Should().Be(new PaidInFull(D2));
    }

    [Fact]
    public void paid_in_full_cannot_become_delinquent()
    {
        Loan paid = NewDraft().Activate(D1).ApplyPayment(Eur("100"), D2);
        Action act = () => paid.MarkDelinquent(D2, 1);
        act.Should().Throw<IllegalTransition>();
    }

    [Fact]
    public void delinquent_cannot_close_directly()
    {
        Loan delinquent = NewDraft().Activate(D1).MarkDelinquent(D2, 1);
        Action act = () => delinquent.Close(D2);
        act.Should().Throw<IllegalTransition>();
    }

    [Fact]
    public void close_from_paid_in_full()
    {
        Loan closed = NewDraft().Activate(D1).ApplyPayment(Eur("100"), D1).Close(D2);
        closed.State.Should().Be(new Closed(D2));
        Action act = () => closed.Activate(D2);
        act.Should().Throw<IllegalTransition>();
    }

    [Fact]
    public void illegal_transition_carries_from_and_to()
    {
        Action act = () => NewDraft().Close(D1);
        IllegalTransition e = act.Should().Throw<IllegalTransition>().Which;
        e.From.Should().Be("DRAFT");
        e.To.Should().Be("CLOSED");
    }

    [Fact]
    public void invalid_arguments_throw_illegal_argument()
    {
        Loan active = NewDraft().Activate(D2);
        Action zeroDays = () => active.MarkDelinquent(D2, 0);
        Action earlyDelinquent = () => active.MarkDelinquent(D1, 1);
        Action earlyPayment = () => active.ApplyPayment(Eur("1"), D1);
        zeroDays.Should().Throw<ArgumentException>().WithMessage("daysPastDue must be at least 1");
        earlyDelinquent.Should().Throw<ArgumentException>().WithMessage("Date 2025-01-10 is before 2025-02-10");
        earlyPayment.Should().Throw<ArgumentException>();
        Loan delinquent = active.MarkDelinquent(D2, 3);
        Action earlyCure = () => delinquent.Cure(D1);
        earlyCure.Should().Throw<ArgumentException>();
        Loan paid = active.ApplyPayment(Eur("100"), D2);
        Action earlyClose = () => paid.Close(D1);
        earlyClose.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void text_forms_follow_the_java_records()
    {
        new Draft().ToString().Should().Be("Draft[]");
        new Active(D1).ToString().Should().Be("Active[since=2025-01-10]");
        new Delinquent(D1, 2).ToString().Should().Be("Delinquent[since=2025-01-10, daysPastDue=2]");
        new PaidInFull(D1).ToString().Should().Be("PaidInFull[on=2025-01-10]");
        new Closed(D1).ToString().Should().Be("Closed[on=2025-01-10]");
        Loan loan = NewDraft();
        loan.ToString().Should().Be("Loan[" + loan.Id + ", Draft[]]");
    }
}
