using FluentAssertions;
using LoanServicing.LoanService.Application.Port.In;
using LoanServicing.LoanService.Application.Service;
using LoanServicing.LoanService.Application.Testing;
using LoanServicing.LoanService.Domain.Error;
using LoanServicing.LoanService.Domain.Event;
using LoanServicing.LoanService.Domain.Model;

namespace LoanServicing.LoanService.Application.Tests.Service;

public class ActivateLoanServiceTest
{
    private readonly InMemoryLoanRepository _repository = new();
    private readonly RecordingLoanEventPublisher _publisher = new();
    private readonly ActivateLoanService _service;

    public ActivateLoanServiceTest()
    {
        _service = new ActivateLoanService(_repository, _publisher, FixedClock.At(Fixtures.Today));
    }

    [Fact]
    public void happy_path()
    {
        var loan = Fixtures.Stored(_repository, false);
        var result = _service.Handle(new IActivateLoan.Command(loan.Id));
        result.State.Should().Be(new Active(Fixtures.Today));
        _repository.FindById(loan.Id).Should().BeSameAs(loan);
        _publisher.Published.Should().Equal(new LoanActivated(loan.Id, Fixtures.Today));
    }

    [Fact]
    public void not_found()
    {
        var unknown = LoanId.NewId();
        var act = () => _service.Handle(new IActivateLoan.Command(unknown));
        act.Should().Throw<LoanNotFound>();
        _publisher.Published.Should().BeEmpty();
    }

    [Fact]
    public void rejected()
    {
        var loan = Fixtures.Stored(_repository, true);
        var act = () => _service.Handle(new IActivateLoan.Command(loan.Id));
        act.Should().Throw<IllegalTransition>();
        _publisher.Published.Should().BeEmpty();
    }

    [Fact]
    public void failed_save()
    {
        var loan = Fixtures.Stored(_repository, false);
        _repository.FailOnSave(new InvalidOperationException("db down"));
        var act = () => _service.Handle(new IActivateLoan.Command(loan.Id));
        act.Should().Throw<InvalidOperationException>();
        _publisher.Published.Should().BeEmpty();
    }
}
