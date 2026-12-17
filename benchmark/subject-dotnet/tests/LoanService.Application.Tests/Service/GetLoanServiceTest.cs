using FluentAssertions;
using LoanServicing.LoanService.Application.Port.In;
using LoanServicing.LoanService.Application.Service;
using LoanServicing.LoanService.Application.Testing;
using LoanServicing.LoanService.Domain.Error;
using LoanServicing.LoanService.Domain.Model;

namespace LoanServicing.LoanService.Application.Tests.Service;

public class GetLoanServiceTest
{
    private readonly InMemoryLoanRepository _repository = new();
    private readonly GetLoanService _service;

    public GetLoanServiceTest()
    {
        _service = new GetLoanService(_repository);
    }

    [Fact]
    public void happy_path()
    {
        var loan = Fixtures.Stored(_repository, false);
        _service.Handle(new IGetLoan.Command(loan.Id)).Should().BeSameAs(loan);
    }

    [Fact]
    public void not_found()
    {
        var act = () => _service.Handle(new IGetLoan.Command(LoanId.NewId()));
        act.Should().Throw<LoanNotFound>();
    }
}
