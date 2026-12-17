using System.Globalization;
using FluentAssertions;
using LoanServicing.LoanDomain.Error;
using LoanServicing.LoanDomain.Event;
using LoanServicing.LoanDomain.Model;

namespace LoanServicing.LoanDomain.Tests.Model;

/// <summary>.NET only: the Java value semantics of the new records (record equals, copied lists, record toString).</summary>
public class ValueSemanticsTests
{
    private static readonly Currency EUR = Currency.GetInstance("EUR");
    private static readonly DateOnly D1 = new(2025, 1, 10);

    private static Money Eur(string v) => new(decimal.Parse(v, NumberStyles.Float, CultureInfo.InvariantCulture), EUR);

    [Fact]
    public void interest_rate_equality_includes_the_scale()
    {
        InterestRate.OfPercent("12").Should().NotBe(InterestRate.OfPercent("12.0"));
        InterestRate.OfPercent("12").Should().Be(InterestRate.OfPercent("12"));
        InterestRate.OfPercent("12").GetHashCode().Should().Be(InterestRate.OfPercent("12").GetHashCode());
    }

    [Fact]
    public void interest_rate_prints_like_a_java_record()
    {
        InterestRate.OfPercent("7.35").ToString().Should().Be("InterestRate[annualPercent=7.35]");
        new Term(3).ToString().Should().Be("Term[months=3]");
    }

    [Fact]
    public void interest_rate_rejects_out_of_range_with_the_value_in_the_message()
    {
        Action act = () => InterestRate.OfPercent("100.01");
        act.Should().Throw<ArgumentException>().WithMessage("Interest rate must be between 0 and 100 but was 100.01");
    }

    [Fact]
    public void schedule_copies_and_compares_its_installments()
    {
        Installment one = Installment.Scheduled(1, D1, Eur("10"), Eur("1"));
        var list = new List<Installment> { one };
        var schedule = new RepaymentSchedule(list);
        list.Clear();
        schedule.Installments.Should().HaveCount(1);
        schedule.Should().Be(new RepaymentSchedule([one]));
        schedule.GetHashCode().Should().Be(new RepaymentSchedule([one]).GetHashCode());
        schedule.Should().NotBe(new RepaymentSchedule([Installment.Scheduled(1, D1, Eur("11"), Eur("1"))]));
        schedule.Installments.Should().NotBeAssignableTo<List<Installment>>();
    }

    [Fact]
    public void schedule_needs_at_least_one_installment()
    {
        Action act = () => _ = new RepaymentSchedule([]);
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void payment_application_copies_and_compares_its_lines()
    {
        var id = PaymentId.NewId();
        var lines = new List<InstallmentAllocation> { new(1, Eur("1"), Eur("2")) };
        var result = new PaymentApplication(id, Eur("3"), Eur("0"), lines);
        lines.Clear();
        result.Lines.Should().HaveCount(1);
        result.Should().Be(new PaymentApplication(id, Eur("3"), Eur("0"), [new InstallmentAllocation(1, Eur("1"), Eur("2"))]));
        result.Should().NotBe(new PaymentApplication(id, Eur("3"), Eur("0"), []));
    }

    [Fact]
    public void installment_rejects_bad_numbers_and_overpaid_parts()
    {
        Action number = () => _ = new Installment(0, D1, Eur("1"), Eur("1"), Eur("0"), Eur("0"));
        Action overpaid = () => _ = new Installment(1, D1, Eur("1"), Eur("1"), Eur("2"), Eur("0"));
        number.Should().Throw<ArgumentException>();
        overpaid.Should().Throw<ArgumentException>().WithMessage("Installment 1 is paid beyond what is due");
    }

    [Fact]
    public void installment_pays_interest_and_principal_into_a_new_instance()
    {
        Installment scheduled = Installment.Scheduled(1, D1, Eur("10"), Eur("1"));
        Installment paid = scheduled.Pay(Eur("1"), Eur("4"));
        scheduled.IsSettled().Should().BeFalse();
        paid.PrincipalOutstanding().Should().Be(Eur("6.00"));
        paid.InterestOutstanding().Should().Be(Eur("0.00"));
        paid.Pay(Eur("0"), Eur("6")).IsSettled().Should().BeTrue();
    }

    [Fact]
    public void domain_types_print_in_the_java_record_form()
    {
        var loanId = new LoanId(Guid.Parse("01900000-0000-7000-8000-000000000001"));
        new LoanActivated(loanId, D1).ToString().Should().Be("LoanActivated[loanId=" + loanId + ", on=2025-01-10]");
        new LoanDelinquent(loanId, D1, 30).ToString().Should().Be("LoanDelinquent[loanId=" + loanId + ", on=2025-01-10, daysPastDue=30]");
        new InstallmentAllocation(2, Eur("1"), Eur("2")).ToString().Should().Be(
            "InstallmentAllocation[installmentNumber=2, interest=Money[amount=1.00, currency=EUR], principal=Money[amount=2.00, currency=EUR]]");
        Installment.Scheduled(1, D1, Eur("10"), Eur("1")).ToString().Should().Be(
            "Installment[number=1, dueDate=2025-01-10, principalDue=Money[amount=10.00, currency=EUR], "
            + "interestDue=Money[amount=1.00, currency=EUR], principalPaid=Money[amount=0.00, currency=EUR], "
            + "interestPaid=Money[amount=0.00, currency=EUR]]");
        LoanServicing.LoanDomain.Service.DelinquencyPolicy.Standard().ToString().Should().Be("DelinquencyPolicy[thresholdDays=30]");
    }

    [Fact]
    public void event_set_is_closed_to_this_assembly()
    {
        typeof(LoanEvent).Assembly.GetTypes().Where(t => t.IsSubclassOf(typeof(LoanEvent))).Select(t => t.Name).Order(StringComparer.Ordinal)
            .Should().Equal("LoanActivated", "LoanClosed", "LoanCured", "LoanDelinquent", "LoanOriginated", "LoanPaidInFull", "PaymentApplied");
        // The record's synthesized copy constructor is protected; the constructor that builds an event is not.
        System.Reflection.ConstructorInfo[] constructors = typeof(LoanEvent).GetConstructors(
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
        constructors.Should().NotContain(c => c.IsPublic);
        constructors.Single(c => c.GetParameters().Single().ParameterType == typeof(LoanId)).IsFamilyAndAssembly.Should().BeTrue();
    }
}
