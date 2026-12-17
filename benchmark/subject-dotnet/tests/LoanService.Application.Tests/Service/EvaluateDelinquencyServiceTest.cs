using FluentAssertions;
using LoanServicing.LoanService.Application.Port.In;
using LoanServicing.LoanService.Application.Service;
using LoanServicing.LoanService.Application.Testing;
using LoanServicing.LoanService.Domain.Error;
using LoanServicing.LoanService.Domain.Event;
using LoanServicing.LoanService.Domain.Model;
using LoanServicing.LoanService.Domain.Service;

namespace LoanServicing.LoanService.Application.Tests.Service;

public class EvaluateDelinquencyServiceTest
{
    private static readonly DateOnly Late = Fixtures.FirstDue.AddDays(30);

    private readonly InMemoryLoanRepository _repository = new();
    private readonly RecordingLoanEventPublisher _publisher = new();

    private EvaluateDelinquencyService ServiceAt(DateOnly today) =>
        new(_repository, _publisher, FixedClock.At(today), DelinquencyPolicy.Standard());

    [Fact]
    public void happy_path()
    {
        var loan = Fixtures.Stored(_repository, true);
        var result = ServiceAt(Late).Handle(new IEvaluateDelinquency.Command(loan.Id));
        result.State.Should().Be(new Delinquent(Late, 30));
        _publisher.Published.Should().Equal(new LoanDelinquent(loan.Id, 30, Late));
    }

    [Fact]
    public void under_threshold()
    {
        var loan = Fixtures.Stored(_repository, true);
        ServiceAt(Late.AddDays(-1)).Handle(new IEvaluateDelinquency.Command(loan.Id));
        loan.State.Should().Be(new Active(Fixtures.Today));
        _publisher.Published.Should().BeEmpty();
    }

    [Fact]
    public void not_found()
    {
        var act = () => ServiceAt(Late).Handle(new IEvaluateDelinquency.Command(LoanId.NewId()));
        act.Should().Throw<LoanNotFound>();
    }

    [Fact]
    public void failed_save()
    {
        var loan = Fixtures.Stored(_repository, true);
        _repository.FailOnSave(new InvalidOperationException("db down"));
        var act = () => ServiceAt(Late).Handle(new IEvaluateDelinquency.Command(loan.Id));
        act.Should().Throw<InvalidOperationException>();
        _publisher.Published.Should().BeEmpty();
    }
}
