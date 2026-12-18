using FluentAssertions;
using LoanServicing.LoanService.Application.Port.In;
using LoanServicing.LoanService.Application.Service;
using LoanServicing.LoanService.Application.Testing;
using LoanServicing.LoanService.Domain.Error;
using LoanServicing.LoanService.Domain.Event;
using LoanServicing.LoanService.Domain.Model;

namespace LoanServicing.LoanService.Application.Tests.Service;

public class CloseLoanServiceTest
{
    private readonly InMemoryLoanRepository _repository = new();
    private readonly RecordingLoanEventPublisher _publisher = new();
    private readonly CloseLoanService _service;

    public CloseLoanServiceTest()
    {
        _service = new CloseLoanService(_repository, _publisher, FixedClock.At(Fixtures.Today));
    }

    private Loan PaidInFull()
    {
        var loan = Fixtures.Stored(_repository, true);
        loan.ApplyPayment(new PaymentId(Guid.NewGuid()), Fixtures.EurAmount("100.00"), Fixtures.Today);
        loan.PullEvents();
        return loan;
    }

    [Fact]
    public void happy_path()
    {
        var loan = PaidInFull();
        var result = _service.Handle(new ICloseLoan.Command(loan.Id));
        result.State.Should().Be(new Closed(Fixtures.Today));
        _repository.FindById(loan.Id).Should().BeSameAs(loan);
        _publisher.Published.Should().Equal(new LoanClosed(loan.Id, Fixtures.Today));
    }

    [Fact]
    public void not_found()
    {
        var unknown = LoanId.NewId();
        var act = () => _service.Handle(new ICloseLoan.Command(unknown));
        act.Should().Throw<LoanNotFound>();
        _publisher.Published.Should().BeEmpty();
    }

    [Fact]
    public void rejected()
    {
        var loan = Fixtures.Stored(_repository, true);
        var act = () => _service.Handle(new ICloseLoan.Command(loan.Id));
        act.Should().Throw<IllegalTransition>();
        _publisher.Published.Should().BeEmpty();
    }

    [Fact]
    public void failed_save()
    {
        var loan = PaidInFull();
        _repository.FailOnSave(new InvalidOperationException("db down"));
        var act = () => _service.Handle(new ICloseLoan.Command(loan.Id));
        act.Should().Throw<InvalidOperationException>();
        _publisher.Published.Should().BeEmpty();
    }
}
