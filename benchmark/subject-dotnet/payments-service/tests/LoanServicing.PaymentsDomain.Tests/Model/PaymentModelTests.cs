using System.Globalization;
using FluentAssertions;
using LoanServicing.PaymentsDomain.Error;
using LoanServicing.PaymentsDomain.Model;

namespace LoanServicing.PaymentsDomain.Tests.Model;

public class PaymentModelTests
{
    private static readonly Currency Eur = Currency.GetInstance("EUR");

    private static Money EurOf(string amount) => new(decimal.Parse(amount, CultureInfo.InvariantCulture), Eur);

    [Fact]
    public void money_keeps_the_currencys_scale_and_refuses_rounding()
    {
        EurOf("5").Amount.ToString(CultureInfo.InvariantCulture).Should().Be("5.00");
        EurOf("5.10").Amount.ToString(CultureInfo.InvariantCulture).Should().Be("5.10");
        EurOf("1.500").Amount.ToString(CultureInfo.InvariantCulture).Should().Be("1.50");
        ((Action)(() => EurOf("5.001"))).Should().Throw<InvalidPayment>();
        ((Action)(() => EurOf("-1.00"))).Should().Throw<InvalidPayment>();
    }

    [Fact]
    public void money_of_two_currencies_does_not_mix()
    {
        Action act = () => EurOf("1.00").Plus(new Money(1m, Currency.GetInstance("USD")));
        act.Should().Throw<InvalidPayment>();
    }

    [Fact]
    public void a_payment_must_be_positive()
    {
        Action act = () => Payment.Receive(PaymentId.NewId(), new LoanId(Guid.NewGuid()), EurOf("0.00"),
            DateOnly.FromDateTime(DateTime.Today));
        act.Should().Throw<InvalidPayment>();
    }

    [Fact]
    public void refund_amounts_are_the_excess_or_the_whole_payment()
    {
        Payment payment = Payment.Receive(PaymentId.NewId(), new LoanId(Guid.NewGuid()), EurOf("100.00"),
            DateOnly.FromDateTime(DateTime.Today));

        payment.RefundAmount(RefundReason.REJECTED).Should().Be(EurOf("100.00"));
        payment.WithApplication(EurOf("80.00"), EurOf("20.00")).RefundAmount(RefundReason.EXCESS)
            .Should().Be(EurOf("20.00"));
    }

    [Fact]
    public void payment_ids_are_v7_and_increase_with_time()
    {
        PaymentId first = PaymentId.NewId();
        Thread.Sleep(2);
        PaymentId second = PaymentId.NewId();

        first.Value.Version.Should().Be(7);
        string.CompareOrdinal(first.Value.ToString(), second.Value.ToString()).Should().BeLessThan(0);
    }

    [Fact]
    public void a_refund_counts_its_attempts()
    {
        Refund refund = Refund.Request(PaymentId.NewId(), EurOf("1.00"), RefundReason.EXCESS);

        Refund failed = refund.Failed(false);
        failed.Status.Should().Be(RefundStatus.PENDING);
        failed.Attempts.Should().Be(1);
        refund.Failed(true).Status.Should().Be(RefundStatus.FAILED);
        refund.Succeeded().Status.Should().Be(RefundStatus.SUCCEEDED);
    }
}
