using FluentAssertions;
using LoanServicing.LoanApplication.Port.Out;
using LoanServicing.LoanBootstrap.Memory;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

namespace LoanServicing.LoanBootstrap.Tests;

/// <summary>.NET only: the wiring choices that Spring Boot made implicitly.</summary>
public class RuntimeContractTests
{
    [Theory]
    [InlineData(null, 8080)]
    [InlineData("", 8080)]
    [InlineData("5081", 5081)]
    [InlineData("0", 0)]
    [InlineData("65535", 65535)]
    public void port_is_the_port_variable_and_8080_without_it(string? value, int expected)
    {
        ListenPort.Resolve(value).Should().Be(expected);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("65536")]
    [InlineData("-1")]
    [InlineData("80 80")]
    public void a_port_that_is_not_a_port_is_refused(string value)
    {
        FluentActions.Invoking(() => ListenPort.Resolve(value)).Should().Throw<ArgumentException>();
    }

    [Fact]
    public async Task the_app_listens_on_all_interfaces_on_the_port_variable()
    {
        await using WebApplication app = LoanServiceApplication.Create(["--PORT=5099"]);
        app.Configuration["urls"].Should().Be("http://*:5099");

        await using WebApplication defaults = LoanServiceApplication.Create([]);
        defaults.Configuration["urls"].Should().Be("http://*:8080");
    }

    [Fact]
    public void the_clock_is_utc_so_today_does_not_depend_on_the_machine()
    {
        var clock = new UtcClock();

        clock.LocalTimeZone.Should().Be(TimeZoneInfo.Utc);
        clock.GetLocalNow().Offset.Should().Be(TimeSpan.Zero);
        clock.GetLocalNow().UtcDateTime.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task the_use_cases_are_singletons_with_a_24_hour_idempotency_ttl()
    {
        await using WebApplication app = LoanServiceApplication.Create([]);

        app.Services.GetRequiredService<TimeProvider>().Should().BeOfType<UtcClock>();
        app.Services.GetRequiredService<ILoanRepository>().Should().BeOfType<InMemoryLoanRepository>();
        app.Services.GetRequiredService<IIdempotencyStore>().Should().BeOfType<InMemoryIdempotencyStore>()
            .And.BeSameAs(app.Services.GetRequiredService<IIdempotencyStore>());
        UseCaseConfiguration.IdempotencyTtl.Should().Be(TimeSpan.FromHours(24));
    }

    [Fact]
    public void the_repository_stores_copies()
    {
        var repository = new InMemoryLoanRepository();
        var loan = LoanServicing.LoanDomain.Model.Loan.Originate(
            LoanServicing.LoanDomain.Model.LoanId.NewId(),
            new LoanServicing.LoanDomain.Model.BorrowerId(Guid.NewGuid()),
            new LoanServicing.LoanDomain.Model.Money(100m, LoanServicing.LoanDomain.Model.Currency.GetInstance("EUR")),
            new LoanServicing.LoanDomain.Model.InterestRate(5m),
            new LoanServicing.LoanDomain.Model.Term(3),
            new DateOnly(2030, 1, 1));
        repository.Save(loan);

        loan.Activate(new DateOnly(2030, 1, 1));

        repository.FindById(loan.Id)!.State.Should().BeOfType<LoanServicing.LoanDomain.Model.Draft>();
        repository.FindById(loan.Id).Should().NotBeSameAs(repository.FindById(loan.Id));
    }
}
