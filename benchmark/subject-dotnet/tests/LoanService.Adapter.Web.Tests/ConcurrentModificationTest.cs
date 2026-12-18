using FluentAssertions;
using LoanServicing.LoanService.Application.Error;
using LoanServicing.LoanService.Application.Port.In;
using LoanServicing.LoanService.Domain.Model;
using NSubstitute;

namespace LoanServicing.LoanService.Adapter.Web.Tests;

/// <summary>ADR-0019: a lost optimistic-locking race is answered 409, with its own problem type and code.</summary>
public sealed class ConcurrentModificationTest : IDisposable
{
    private readonly WebTestHost _host = new();

    public void Dispose() => _host.Dispose();

    [Fact]
    public async Task concurrent_modification_is_409()
    {
        var loanId = LoanId.NewId();
        _host.ActivateLoan.Handle(Arg.Any<IActivateLoan.Command>()).Returns(_ => throw new ConcurrentModification(loanId.Value));

        var response = await _host.Post($"/v1/loans/{loanId}/activation");

        ((int)response.StatusCode).Should().Be(409);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        var body = await WebTestHost.Json(response);
        body["type"]!.GetValue<string>().Should().Be("/problems/concurrent-modification");
        body["code"]!.GetValue<string>().Should().Be("concurrent-modification");
        body["status"]!.GetValue<int>().Should().Be(409);
        body["title"]!.GetValue<string>().Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task a_conflict_is_not_stored_so_the_same_key_can_retry()
    {
        var loanId = LoanId.NewId();
        var key = Guid.NewGuid().ToString();
        _host.ActivateLoan.Handle(Arg.Any<IActivateLoan.Command>()).Returns(_ => throw new ConcurrentModification(loanId.Value));

        for (var i = 0; i < 2; i++)
        {
            var response = await _host.Post($"/v1/loans/{loanId}/activation", key);
            ((int)response.StatusCode).Should().Be(409);
        }
    }
}
