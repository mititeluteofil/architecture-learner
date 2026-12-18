using FluentAssertions;
using LoanServicing.LoanService.Application.Port.In;
using LoanServicing.LoanService.Domain.Error;
using LoanServicing.LoanService.Domain.Model;
using NSubstitute;

namespace LoanServicing.LoanService.Adapter.Web.Tests;

public sealed class IdempotencyTest : IDisposable
{
    private static readonly string Originate = TestLoans.OriginateBody();
    private static readonly string OtherOriginate = Originate.Replace("1200.00", "1300.00");

    private readonly WebTestHost _host = new();
    private readonly LoanId _loanId = LoanId.NewId();
    private readonly string _key = Guid.NewGuid().ToString();

    public void Dispose() => _host.Dispose();

    private Task<HttpResponseMessage> PostLoan(string key, string? body = null) =>
        _host.Post("/v1/loans", key, body ?? Originate);

    [Fact]
    public async Task replay_returns_the_stored_response_and_runs_the_use_case_once()
    {
        _host.OriginateLoan.Handle(Arg.Any<IOriginateLoan.Command>()).Returns(_ => TestLoans.Draft());

        var first = await PostLoan(_key);
        ((int)first.StatusCode).Should().Be(201);
        var firstBody = await first.Content.ReadAsStringAsync();
        var second = await PostLoan(_key);
        ((int)second.StatusCode).Should().Be(201);

        (await second.Content.ReadAsStringAsync()).Should().Be(firstBody);
        _host.OriginateLoan.Received(1).Handle(Arg.Any<IOriginateLoan.Command>());
    }

    [Fact]
    public async Task replay_of_origination_keeps_the_location()
    {
        var loan = TestLoans.Draft();
        _host.OriginateLoan.Handle(Arg.Any<IOriginateLoan.Command>()).Returns(loan);

        ((int)(await PostLoan(_key)).StatusCode).Should().Be(201);
        var replay = await PostLoan(_key);

        ((int)replay.StatusCode).Should().Be(201);
        replay.Headers.Location!.ToString().Should().Be($"http://localhost/v1/loans/{loan.Id}");
        (await WebTestHost.Json(replay))["id"]!.GetValue<string>().Should().Be(loan.Id.ToString());
        _host.OriginateLoan.Received(1).Handle(Arg.Any<IOriginateLoan.Command>());
    }

    [Fact]
    public async Task same_key_with_a_different_body_is_a_conflict()
    {
        _host.OriginateLoan.Handle(Arg.Any<IOriginateLoan.Command>()).Returns(_ => TestLoans.Draft());
        ((int)(await PostLoan(_key)).StatusCode).Should().Be(201);

        var conflict = await PostLoan(_key, OtherOriginate);

        ((int)conflict.StatusCode).Should().Be(422);
        (await WebTestHost.Json(conflict))["code"]!.GetValue<string>().Should().Be("idempotency-conflict");
        _host.OriginateLoan.Received(1).Handle(Arg.Any<IOriginateLoan.Command>());
    }

    [Fact]
    public async Task same_key_on_another_path_is_a_conflict()
    {
        _host.OriginateLoan.Handle(Arg.Any<IOriginateLoan.Command>()).Returns(_ => TestLoans.Draft());
        ((int)(await PostLoan(_key)).StatusCode).Should().Be(201);

        var conflict = await _host.Post($"/v1/loans/{_loanId.Value}/activation", _key);

        ((int)conflict.StatusCode).Should().Be(422);
        (await WebTestHost.Json(conflict))["code"]!.GetValue<string>().Should().Be("idempotency-conflict");
        _host.OriginateLoan.Received(1).Handle(Arg.Any<IOriginateLoan.Command>());
        _host.ActivateLoan.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task a_failed_request_is_not_stored_so_the_key_can_be_retried()
    {
        var calls = 0;
        _host.OriginateLoan.Handle(Arg.Any<IOriginateLoan.Command>()).Returns(_ =>
            calls++ == 0 ? throw new InvalidAmount("too small") : TestLoans.Draft());

        ((int)(await PostLoan(_key)).StatusCode).Should().Be(422);
        ((int)(await PostLoan(_key)).StatusCode).Should().Be(201);
    }

    [Fact]
    public async Task a_key_expires_after_24_hours()
    {
        _host.OriginateLoan.Handle(Arg.Any<IOriginateLoan.Command>()).Returns(_ => TestLoans.Draft());
        ((int)(await PostLoan(_key)).StatusCode).Should().Be(201);

        _host.Clock.Advance(TimeSpan.FromHours(24) - TimeSpan.FromSeconds(1));
        ((int)(await PostLoan(_key)).StatusCode).Should().Be(201);
        _host.OriginateLoan.Received(1).Handle(Arg.Any<IOriginateLoan.Command>());

        _host.Clock.Advance(TimeSpan.FromSeconds(1));
        // Expired: the key is free again, even for a different body.
        ((int)(await PostLoan(_key, OtherOriginate)).StatusCode).Should().Be(201);
        _host.OriginateLoan.Received(2).Handle(Arg.Any<IOriginateLoan.Command>());
    }

    [Fact]
    public async Task concurrent_requests_with_one_key_run_the_use_case_once()
    {
        const int threads = 8;
        _host.OriginateLoan.Handle(Arg.Any<IOriginateLoan.Command>()).Returns(_ =>
        {
            Thread.Sleep(50);
            return TestLoans.Draft();
        });
        using var start = new ManualResetEventSlim();
        var tasks = Enumerable.Range(0, threads).Select(_ => Task.Run(async () =>
        {
            start.Wait();
            var response = await PostLoan(_key);
            return (Status: (int)response.StatusCode, Body: await response.Content.ReadAsStringAsync());
        })).ToArray();
        start.Set();
        var results = await Task.WhenAll(tasks);

        results.Should().OnlyContain(r => r.Status == 201);
        results.Select(r => r.Body).Distinct().Should().HaveCount(1);
        _host.OriginateLoan.Received(1).Handle(Arg.Any<IOriginateLoan.Command>());
    }
}
