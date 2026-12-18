using System.Net;
using FluentAssertions;
using LoanServicing.Loans.Application.Port.In;
using LoanServicing.Loans.Domain.Error;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using static LoanServicing.Loans.Adapter.Web.Tests.WebTestHost;

namespace LoanServicing.Loans.Adapter.Web.Tests;

/// <summary>The optimistic-lock failure maps to 409 (ADR-0014, ADR-0019).</summary>
public sealed class ConcurrentModificationMappingTest : IDisposable
{
    private readonly WebTestHost _host = new();

    public void Dispose() => _host.Dispose();

    [Fact]
    public async Task ConcurrentModificationIs409()
    {
        var loan = DraftLoan();
        _host.Activate.When(a => a.Activate(Arg.Any<IActivateLoan.Command>()))
            .Throw(new ConcurrentModification(loan.Id.ToString(), 3));

        var response = await _host.Post($"/v1/loans/{loan.Id}/activation");

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        var body = await ReadJson(response);
        body.GetProperty("type").GetString().Should().Be("/problems/concurrent-modification");
        body.GetProperty("code").GetString().Should().Be("concurrent-modification");
    }
}
