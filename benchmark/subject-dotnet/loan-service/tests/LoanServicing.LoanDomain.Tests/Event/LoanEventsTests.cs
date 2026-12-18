using System.Globalization;
using FluentAssertions;
using LoanServicing.LoanDomain.Event;
using LoanServicing.LoanDomain.Model;
using LoanServicing.LoanDomain.Service;

namespace LoanServicing.LoanDomain.Tests.Event;

public class LoanEventsTests
{
    private static readonly Currency EUR = Currency.GetInstance("EUR");
    private static readonly DateOnly D1 = new(2025, 1, 10);
    private static readonly DateOnly D2 = new(2025, 2, 10);
    private static readonly DelinquencyPolicy POLICY = DelinquencyPolicy.Standard();

    private static Money Eur(string v) => new(decimal.Parse(v, NumberStyles.Float, CultureInfo.InvariantCulture), EUR);

    private static Loan NewLoan() =>
        Loan.Originate(LoanId.NewId(), new BorrowerId(Guid.NewGuid()), Eur("1000"), InterestRate.OfPercent("12"), new Term(3), D1);

    [Fact]
    public void full_lifecycle_records_events_in_order()
    {
        Loan loan = NewLoan();
        loan.Activate(D1);
        loan.EvaluateDelinquency(D1.AddDays(30), POLICY);
        loan.ApplyPayment(PaymentId.NewId(), Eur("340.02"), D2);
        loan.EvaluateDelinquency(D2, POLICY);
        loan.ApplyPayment(PaymentId.NewId(), loan.Schedule.TotalOutstanding().Plus(Eur("1")), D2);
        loan.Close(D2);

        IReadOnlyList<LoanEvent> events = loan.PullEvents();
        events.Should().HaveCount(8);
        events[0].Should().BeOfType<LoanOriginated>();
        events[1].Should().BeOfType<LoanActivated>();
        events[2].Should().Be(new LoanDelinquent(loan.Id, D1.AddDays(30), 30));
        events[3].Should().BeOfType<PaymentApplied>();
        events[4].Should().Be(new LoanCured(loan.Id, D2));
        events[5].Should().BeOfType<PaymentApplied>();
        events[6].Should().Be(new LoanPaidInFull(loan.Id, D2));
        events[7].Should().Be(new LoanClosed(loan.Id, D2));
    }

    [Fact]
    public void pull_events_drains()
    {
        Loan loan = NewLoan();
        loan.PullEvents().Should().HaveCount(1);
        loan.PullEvents().Should().BeEmpty();
    }

    [Fact]
    public void payment_event_carries_applied_and_excess()
    {
        Loan loan = NewLoan();
        loan.Activate(D1);
        loan.PullEvents();
        PaymentId pid = PaymentId.NewId();
        Money due = loan.Schedule.TotalOutstanding();
        loan.ApplyPayment(pid, due.Plus(Eur("5")), D2);
        loan.PullEvents()[0].Should().Be(new PaymentApplied(loan.Id, pid, due, Eur("5.00"), D2));
    }

    [Fact]
    public void every_event_exposes_the_loan_id()
    {
        Loan loan = NewLoan();
        loan.Activate(D1);
        loan.PullEvents().Should().OnlyContain(e => e.LoanId.Equals(loan.Id));
    }

    [Fact]
    public void version_counts_state_changes()
    {
        Loan loan = NewLoan();
        loan.Version.Should().Be(1);
        loan.Activate(D1);
        loan.Version.Should().Be(2);
        loan.EvaluateDelinquency(D1, POLICY); // nothing due, nothing changes
        loan.Version.Should().Be(2);
    }
}
