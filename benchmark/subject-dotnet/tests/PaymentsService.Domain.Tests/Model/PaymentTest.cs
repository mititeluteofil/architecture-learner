using FluentAssertions;
using LoanServicing.PaymentsService.Domain.Error;
using LoanServicing.PaymentsService.Domain.Model;

namespace LoanServicing.PaymentsService.Domain.Tests.Model;

public class PaymentTest
{
    private static readonly Currency Eur = Currency.Of("EUR");
    private static readonly DateOnly Day = new(2026, 3, 1);

    [Fact]
    public void AReceivedPaymentGetsAVersion7Id()
    {
        var payment = Payment.Receive(Guid.NewGuid(), new Money(5.00m, Eur), Day);

        payment.Id.Value.Version.Should().Be(7);
        PaymentId.NewId().Should().NotBe(PaymentId.NewId());
    }

    [Fact]
    public void APaymentMustBePositive()
    {
        var zero = () => Payment.Receive(Guid.NewGuid(), Money.Zero(Eur), Day);
        var negative = () => Payment.Receive(Guid.NewGuid(), new Money(-1.00m, Eur), Day);
        zero.Should().Throw<InvalidPayment>().Which.Code.Should().Be("invalid-amount");
        negative.Should().Throw<InvalidPayment>();
    }

    [Fact]
    public void ErrorsHaveStableCodes()
    {
        new InvalidPayment("x").Code.Should().Be("invalid-amount");
        new PaymentNotFound(Guid.NewGuid()).Code.Should().Be("payment-not-found");
    }
}
