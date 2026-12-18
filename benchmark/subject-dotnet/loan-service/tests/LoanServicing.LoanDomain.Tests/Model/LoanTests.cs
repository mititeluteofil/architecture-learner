using System.Globalization;
using FluentAssertions;
using LoanServicing.LoanDomain.Error;
using LoanServicing.LoanDomain.Model;
using LoanServicing.LoanDomain.Service;

namespace LoanServicing.LoanDomain.Tests.Model;

public class LoanTests
{
    private static readonly Currency EUR = Currency.GetInstance("EUR");
    private static readonly DateOnly D1 = new(2025, 1, 10);
    private static readonly DateOnly D2 = new(2025, 2, 10);
    private static readonly InterestRate RATE = InterestRate.OfPercent("12");
    private static readonly Term TERM = new(3);
    private static readonly DelinquencyPolicy POLICY = DelinquencyPolicy.Standard();

    private static Money Eur(string v) => new(decimal.Parse(v, NumberStyles.Float, CultureInfo.InvariantCulture), EUR);

    /// <summary>1000.00 at 12% over 3 months, first due on D1: installments of 340.02 / 340.02 / 340.03.</summary>
    private static Loan NewDraft() => Loan.Originate(LoanId.NewId(), new BorrowerId(Guid.NewGuid()), Eur("1000.00"), RATE, TERM, D1);

    private static Loan NewActive()
    {
        Loan loan = NewDraft();
        loan.Activate(D1);
        return loan;
    }

    private static Money TotalDue(Loan loan) => loan.Schedule.TotalOutstanding();

    private static PaymentApplication Pay(Loan loan, Money amount, DateOnly on) => loan.ApplyPayment(PaymentId.NewId(), amount, on);

    [Fact]
    public void originate_holds_mandatory_fields_and_schedule()
    {
        LoanId id = LoanId.NewId();
        var b = new BorrowerId(Guid.NewGuid());
        Loan loan = Loan.Originate(id, b, Eur("1000"), RATE, TERM, D1);
        loan.Id.Should().Be(id);
        loan.Borrower.Should().Be(b);
        loan.Principal.Should().Be(Eur("1000.00"));
        loan.Outstanding.Should().Be(Eur("1000.00"));
        loan.Rate.Should().Be(RATE);
        loan.Term.Should().Be(TERM);
        loan.Schedule.Installments.Should().HaveCount(3);
        loan.State.Should().Be(new Draft());
    }

    [Fact]
    public void originate_rejects_missing_fields_and_zero_principal()
    {
        // A null firstDue cannot be expressed: DateOnly is a value type.
        var b = new BorrowerId(Guid.NewGuid());
        LoanId id = LoanId.NewId();
        Action noId = () => Loan.Originate(null!, b, Eur("1"), RATE, TERM, D1);
        Action noBorrower = () => Loan.Originate(id, null!, Eur("1"), RATE, TERM, D1);
        Action noPrincipal = () => Loan.Originate(id, b, null!, RATE, TERM, D1);
        Action noRate = () => Loan.Originate(id, b, Eur("1"), null!, TERM, D1);
        Action noTerm = () => Loan.Originate(id, b, Eur("1"), RATE, null!, D1);
        Action zero = () => Loan.Originate(id, b, Money.Zero(EUR), RATE, TERM, D1);
        noId.Should().Throw<ArgumentNullException>();
        noBorrower.Should().Throw<ArgumentNullException>();
        noPrincipal.Should().Throw<ArgumentNullException>();
        noRate.Should().Throw<ArgumentNullException>();
        noTerm.Should().Throw<ArgumentNullException>();
        zero.Should().Throw<InvalidAmount>();
    }

    [Fact]
    public void commands_mutate_the_same_instance()
    {
        Loan loan = NewDraft();
        loan.Activate(D1);
        loan.State.Should().Be(new Active(D1));
    }

    [Fact]
    public void equality_is_by_id()
    {
        Loan loan = NewDraft();
        Loan same = Loan.Restore(loan.Id, loan.Borrower, loan.Principal, loan.Rate, loan.Term, loan.Schedule, new Active(D1), 5);
        same.Should().Be(loan);
        same.GetHashCode().Should().Be(loan.GetHashCode());
        NewDraft().Should().NotBe(loan);
    }

    [Fact]
    public void part_payment_keeps_active_and_pays_interest_first()
    {
        Loan loan = NewActive();
        PaymentApplication result = Pay(loan, Eur("100.00"), D2);
        loan.State.Should().Be(new Active(D1));
        result.Applied.Should().Be(Eur("100.00"));
        result.Excess.Should().Be(Eur("0.00"));
        result.Lines.Should().Equal(new InstallmentAllocation(1, Eur("10.00"), Eur("90.00")));
        loan.Outstanding.Should().Be(Eur("910.00"));
    }

    [Fact]
    public void small_payment_goes_to_interest_only()
    {
        Loan loan = NewActive();
        PaymentApplication result = Pay(loan, Eur("4.00"), D2);
        result.Lines.Should().Equal(new InstallmentAllocation(1, Eur("4.00"), Eur("0.00")));
        loan.Outstanding.Should().Be(Eur("1000.00"));
    }

    [Fact]
    public void payment_spans_installments_oldest_first()
    {
        Loan loan = NewActive();
        PaymentApplication result = Pay(loan, Eur("400.00"), D2);
        result.Lines.Should().Equal(
            new InstallmentAllocation(1, Eur("10.00"), Eur("330.02")),
            new InstallmentAllocation(2, Eur("6.70"), Eur("53.28")));
        loan.Schedule.Installments[0].IsSettled().Should().BeTrue();
        loan.Schedule.OldestUnsettled()!.Number.Should().Be(2);
    }

    [Fact]
    public void full_payment_moves_to_paid_in_full()
    {
        Loan loan = NewActive();
        PaymentApplication result = Pay(loan, TotalDue(loan), D2);
        loan.State.Should().Be(new PaidInFull(D2));
        loan.Outstanding.IsZero().Should().BeTrue();
        result.Excess.IsZero().Should().BeTrue();
    }

    [Fact]
    public void overpayment_returns_excess()
    {
        Loan loan = NewActive();
        Money due = TotalDue(loan);
        PaymentApplication result = Pay(loan, due.Plus(Eur("25.50")), D2);
        loan.State.Should().Be(new PaidInFull(D2));
        result.Applied.Should().Be(due);
        result.Excess.Should().Be(Eur("25.50"));
    }

    [Fact]
    public void payments_accumulate()
    {
        Loan loan = NewActive();
        Money due = TotalDue(loan);
        Money first = Eur("500.00");
        Pay(loan, first, D1);
        Pay(loan, due.Minus(first), D2);
        loan.State.Should().Be(new PaidInFull(D2));
    }

    [Fact]
    public void zero_payment_is_invalid_amount_and_changes_nothing()
    {
        Loan loan = NewActive();
        long version = loan.Version;
        Action act = () => Pay(loan, Money.Zero(EUR), D2);
        act.Should().Throw<InvalidAmount>();
        loan.Version.Should().Be(version);
        loan.Outstanding.Should().Be(Eur("1000.00"));
    }

    [Fact]
    public void payment_in_other_currency_is_currency_mismatch_and_changes_nothing()
    {
        Loan loan = NewActive();
        loan.PullEvents();
        var usd = new Money(1m, Currency.GetInstance("USD"));
        Action act = () => Pay(loan, usd, D2);
        act.Should().Throw<CurrencyMismatch>();
        loan.PullEvents().Should().BeEmpty();
        loan.Outstanding.Should().Be(Eur("1000.00"));
    }

    [Fact]
    public void payment_on_draft_paid_or_closed_loan_is_illegal()
    {
        Action onDraft = () => Pay(NewDraft(), Eur("1"), D1);
        onDraft.Should().Throw<IllegalTransition>();
        Loan paid = NewActive();
        Pay(paid, TotalDue(paid), D1);
        Action onPaid = () => Pay(paid, Eur("1"), D2);
        onPaid.Should().Throw<IllegalTransition>();
        paid.Close(D2);
        Action onClosed = () => Pay(paid, Eur("1"), D2);
        onClosed.Should().Throw<IllegalTransition>();
    }

    [Fact]
    public void part_payment_on_delinquent_stays_delinquent_until_evaluated()
    {
        Loan loan = NewActive();
        loan.EvaluateDelinquency(D1.AddDays(30), POLICY);
        loan.State.Should().BeOfType<Delinquent>();
        Pay(loan, Eur("10"), D2);
        loan.State.Should().BeOfType<Delinquent>();
        Pay(loan, Eur("330.02"), D2);
        loan.State.Should().BeOfType<Delinquent>();
        loan.EvaluateDelinquency(D2, POLICY);
        loan.State.Should().Be(new Active(D2));
    }

    [Fact]
    public void full_payment_on_delinquent_moves_to_paid_in_full()
    {
        Loan loan = NewActive();
        loan.EvaluateDelinquency(D1.AddDays(30), POLICY);
        Pay(loan, TotalDue(loan), D2);
        loan.State.Should().Be(new PaidInFull(D2));
    }

    [Fact]
    public void thirty_days_past_due_is_delinquent_twenty_nine_is_not()
    {
        Loan loan = NewActive();
        loan.EvaluateDelinquency(D1.AddDays(29), POLICY);
        loan.State.Should().Be(new Active(D1));
        loan.EvaluateDelinquency(D1.AddDays(30), POLICY);
        loan.State.Should().Be(new Delinquent(D1.AddDays(30), 30));
    }

    [Fact]
    public void nothing_is_overdue_on_the_first_due_date()
    {
        Loan loan = NewActive();
        loan.EvaluateDelinquency(D1, POLICY);
        loan.State.Should().Be(new Active(D1));
    }

    [Fact]
    public void delinquent_days_grow_without_new_event_and_keep_since()
    {
        Loan loan = NewActive();
        loan.EvaluateDelinquency(D1.AddDays(30), POLICY);
        loan.PullEvents();
        loan.EvaluateDelinquency(D1.AddDays(35), POLICY);
        loan.State.Should().Be(new Delinquent(D1.AddDays(30), 35));
        loan.PullEvents().Should().BeEmpty();
    }

    [Fact]
    public void evaluation_does_nothing_on_draft_paid_and_closed()
    {
        Loan draft = NewDraft();
        draft.EvaluateDelinquency(D1.AddDays(90), POLICY);
        draft.State.Should().Be(new Draft());
        Loan paid = NewActive();
        Pay(paid, TotalDue(paid), D1);
        paid.EvaluateDelinquency(D1.AddDays(90), POLICY);
        paid.State.Should().Be(new PaidInFull(D1));
        paid.Close(D2);
        paid.EvaluateDelinquency(D2.AddDays(90), POLICY);
        paid.State.Should().Be(new Closed(D2));
    }

    [Fact]
    public void delinquent_cannot_close_directly()
    {
        Loan delinquent = NewActive();
        delinquent.EvaluateDelinquency(D1.AddDays(30), POLICY);
        Action act = () => delinquent.Close(D2);
        act.Should().Throw<IllegalTransition>();
    }

    [Fact]
    public void close_from_paid_in_full()
    {
        Loan loan = NewActive();
        Pay(loan, TotalDue(loan), D1);
        loan.Close(D2);
        loan.State.Should().Be(new Closed(D2));
        Action act = () => loan.Activate(D2);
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
    public void dates_before_the_state_date_are_rejected()
    {
        Loan active = NewDraft();
        active.Activate(D2);
        Action evaluate = () => active.EvaluateDelinquency(D1, POLICY);
        Action pay = () => Pay(active, Eur("1"), D1);
        evaluate.Should().Throw<ArgumentException>();
        pay.Should().Throw<ArgumentException>();
        Loan paid = NewActive();
        Pay(paid, TotalDue(paid), D2);
        Action close = () => paid.Close(D1);
        close.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void restore_records_no_events_and_keeps_version()
    {
        Loan loan = NewActive();
        Loan copy = Loan.Restore(loan.Id, loan.Borrower, loan.Principal, loan.Rate, loan.Term, loan.Schedule, loan.State, loan.Version);
        copy.PullEvents().Should().BeEmpty();
        copy.Version.Should().Be(loan.Version);
        copy.Schedule.Should().Be(loan.Schedule);
    }
}
