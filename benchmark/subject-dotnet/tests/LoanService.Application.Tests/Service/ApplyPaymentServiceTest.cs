using FluentAssertions;
using LoanServicing.LoanService.Application.Port.In;
using LoanServicing.LoanService.Application.Service;
using LoanServicing.LoanService.Application.Testing;
using LoanServicing.LoanService.Domain.Error;
using LoanServicing.LoanService.Domain.Event;
using LoanServicing.LoanService.Domain.Model;

namespace LoanServicing.LoanService.Application.Tests.Service;

public class ApplyPaymentServiceTest
{
    private static readonly DateOnly On = Fixtures.FirstDue;

    private readonly InMemoryLoanRepository _repository = new();
    private readonly RecordingLoanEventPublisher _publisher = new();

    private ApplyPaymentService Service(StubExchangeRates rates) => new(_repository, _publisher, rates);

    private static IApplyPayment.Command Pay(Loan loan, Money amount) =>
        new(loan.Id, Fixtures.NewPaymentId(), amount, On);

    [Fact]
    public void happy_path()
    {
        var loan = Fixtures.Stored(_repository, true);
        var rates = new StubExchangeRates(null);
        var command = Pay(loan, Fixtures.EurAmount("30.00"));
        var result = Service(rates).Handle(command);
        result.Applied.Should().Be(Fixtures.EurAmount("30.00"));
        loan.Outstanding.Should().Be(Fixtures.EurAmount("70.00"));
        _publisher.Published.Should().Equal(
            new PaymentApplied(loan.Id, command.PaymentId, Fixtures.EurAmount("30.00"), Fixtures.EurAmount("0.00"), On));
        rates.Lookups.Should().Be(0);
    }

    [Fact]
    public void paid_in_full()
    {
        var loan = Fixtures.Stored(_repository, true);
        Service(new StubExchangeRates(null)).Handle(Pay(loan, Fixtures.EurAmount("100.00")));
        _publisher.Published.Select(e => e.GetType()).Should().Equal(typeof(PaymentApplied), typeof(LoanPaidInFull));
    }

    [Fact]
    public void not_found()
    {
        var command = new IApplyPayment.Command(LoanId.NewId(), Fixtures.NewPaymentId(), Fixtures.EurAmount("1.00"), On);
        var act = () => Service(new StubExchangeRates(null)).Handle(command);
        act.Should().Throw<LoanNotFound>();
    }

    [Fact]
    public void failed_save()
    {
        var loan = Fixtures.Stored(_repository, true);
        _repository.FailOnSave(new InvalidOperationException("db down"));
        var act = () => Service(new StubExchangeRates(null)).Handle(Pay(loan, Fixtures.EurAmount("10.00")));
        act.Should().Throw<InvalidOperationException>();
        _publisher.Published.Should().BeEmpty();
    }

    [Fact]
    public void currency_conversion()
    {
        var loan = Fixtures.Stored(_repository, true);
        var rates = new StubExchangeRates(0.50m);
        var usd = new Money(40.00m, Fixtures.Usd);
        var result = Service(rates).Handle(Pay(loan, usd));
        result.Applied.Should().Be(Fixtures.EurAmount("20.00"));
        loan.Outstanding.Should().Be(Fixtures.EurAmount("80.00"));
        _publisher.Published.Should().HaveCount(1);
        rates.Lookups.Should().Be(1);
    }

    [Fact]
    public void no_rate()
    {
        var loan = Fixtures.Stored(_repository, true);
        _repository.FailOnSave(new InvalidOperationException("save must not be called"));
        var usd = new Money(40.00m, Fixtures.Usd);
        var act = () => Service(new StubExchangeRates(null)).Handle(Pay(loan, usd));
        var e = act.Should().Throw<CurrencyMismatch>().Which;
        e.Expected.Should().Be(Fixtures.Eur);
        e.Actual.Should().Be(Currency.Of("USD"));
        loan.Outstanding.Should().Be(Fixtures.EurAmount("100.00"));
        _publisher.Published.Should().BeEmpty();
    }
}
