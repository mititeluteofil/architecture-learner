using FluentAssertions;
using LoanServicing.LoanService.Application.Service;
using LoanServicing.LoanService.Application.Testing;
using LoanServicing.LoanService.Domain.Event;
using LoanServicing.LoanService.Domain.Model;

namespace LoanServicing.LoanService.Application.Tests.Service;

public class OriginateLoanServiceTest
{
    private readonly InMemoryLoanRepository _repository = new();
    private readonly RecordingLoanEventPublisher _publisher = new();
    private readonly OriginateLoanService _service;

    public OriginateLoanServiceTest()
    {
        _service = new OriginateLoanService(_repository, _publisher);
    }

    [Fact]
    public void happy_path()
    {
        var loan = _service.Handle(Fixtures.OriginateCommand());
        loan.State.Should().Be(new Draft());
        _repository.FindById(loan.Id).Should().BeSameAs(loan);
        _publisher.Published.Should().ContainSingle().Which.Should().BeOfType<LoanOriginated>();
        loan.PullEvents().Should().BeEmpty();
    }

    [Fact]
    public void failed_save()
    {
        _repository.FailOnSave(new InvalidOperationException("db down"));
        var command = Fixtures.OriginateCommand();
        var act = () => _service.Handle(command);
        act.Should().Throw<InvalidOperationException>();
        _publisher.Published.Should().BeEmpty();
    }
}
