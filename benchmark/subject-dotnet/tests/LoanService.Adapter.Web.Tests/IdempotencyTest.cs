using FluentAssertions;
using LoanServicing.LoanService.Application.Port.In;
using LoanServicing.LoanService.Domain.Error;
using LoanServicing.LoanService.Domain.Model;
using NSubstitute;

namespace LoanServicing.LoanService.Adapter.Web.Tests;

public sealed class IdempotencyTest : IDisposable
{
    private const string Payment = """{"amount":{"amount":"100.00","currency":"EUR"},"receivedOn":"2026-02-01"}""";

    private readonly WebTestHost _host = new();
    private readonly LoanId _loanId = LoanId.NewId();
    private readonly string _key = Guid.NewGuid().ToString();

    public void Dispose() => _host.Dispose();

    private static PaymentApplication AnApplication()
    {
        var zero = Money.Zero(TestLoans.Eur);
        return new PaymentApplication(new PaymentId(Guid.NewGuid()), zero, zero, []);
    }

    private Task<HttpResponseMessage> Pay(Guid id, string key, string body) =>
        _host.Post($"/v1/loans/{id}/payments", key, body);

    private Task<HttpResponseMessage> Originate(string key) => _host.Post("/v1/loans", key, TestLoans.OriginateBody());

    [Fact]
    public async Task replay_returns_the_stored_response_and_applies_the_payment_once()
    {
        _host.ApplyPayment.Handle(Arg.Any<IApplyPayment.Command>()).Returns(_ => AnApplication());

        var first = await Pay(_loanId.Value, _key, Payment);
        first.IsSuccessStatusCode.Should().BeTrue();
        var firstBody = await first.Content.ReadAsStringAsync();
        var second = await Pay(_loanId.Value, _key, Payment);
        second.IsSuccessStatusCode.Should().BeTrue();

        (await second.Content.ReadAsStringAsync()).Should().Be(firstBody);
        _host.ApplyPayment.Received(1).Handle(Arg.Any<IApplyPayment.Command>());
    }

    [Fact]
    public async Task replay_of_origination_keeps_the_location()
    {
        var loan = TestLoans.Draft();
        _host.OriginateLoan.Handle(Arg.Any<IOriginateLoan.Command>()).Returns(loan);

        ((int)(await Originate(_key)).StatusCode).Should().Be(201);
        var replay = await Originate(_key);

        ((int)replay.StatusCode).Should().Be(201);
        replay.Headers.Location!.ToString().Should().Be($"http://localhost/v1/loans/{loan.Id}");
        (await WebTestHost.Json(replay))["id"]!.GetValue<string>().Should().Be(loan.Id.ToString());
        _host.OriginateLoan.Received(1).Handle(Arg.Any<IOriginateLoan.Command>());
    }

    [Fact]
    public async Task same_key_with_a_different_body_is_a_conflict()
    {
        _host.ApplyPayment.Handle(Arg.Any<IApplyPayment.Command>()).Returns(_ => AnApplication());
        ((int)(await Pay(_loanId.Value, _key, Payment)).StatusCode).Should().Be(200);

        var conflict = await Pay(_loanId.Value, _key, Payment.Replace("100.00", "101.00"));

        ((int)conflict.StatusCode).Should().Be(422);
        (await WebTestHost.Json(conflict))["code"]!.GetValue<string>().Should().Be("idempotency-conflict");
        _host.ApplyPayment.Received(1).Handle(Arg.Any<IApplyPayment.Command>());
    }

    [Fact]
    public async Task same_key_on_another_path_is_a_conflict()
    {
        _host.ApplyPayment.Handle(Arg.Any<IApplyPayment.Command>()).Returns(_ => AnApplication());
        ((int)(await Pay(_loanId.Value, _key, Payment)).StatusCode).Should().Be(200);

        var conflict = await Pay(LoanId.NewId().Value, _key, Payment);

        ((int)conflict.StatusCode).Should().Be(422);
        (await WebTestHost.Json(conflict))["code"]!.GetValue<string>().Should().Be("idempotency-conflict");
        _host.ApplyPayment.Received(1).Handle(Arg.Any<IApplyPayment.Command>());
    }

    [Fact]
    public async Task a_failed_request_is_not_stored_so_the_key_can_be_retried()
    {
        var calls = 0;
        _host.ApplyPayment.Handle(Arg.Any<IApplyPayment.Command>()).Returns(_ =>
            calls++ == 0 ? throw new LoanNotFound(_loanId.Value) : AnApplication());

        ((int)(await Pay(_loanId.Value, _key, Payment)).StatusCode).Should().Be(404);
        ((int)(await Pay(_loanId.Value, _key, Payment)).StatusCode).Should().Be(200);
    }

    [Fact]
    public async Task a_key_expires_after_24_hours()
    {
        _host.ApplyPayment.Handle(Arg.Any<IApplyPayment.Command>()).Returns(_ => AnApplication());
        ((int)(await Pay(_loanId.Value, _key, Payment)).StatusCode).Should().Be(200);

        _host.Clock.Advance(TimeSpan.FromHours(24) - TimeSpan.FromSeconds(1));
        ((int)(await Pay(_loanId.Value, _key, Payment)).StatusCode).Should().Be(200);
        _host.ApplyPayment.Received(1).Handle(Arg.Any<IApplyPayment.Command>());

        _host.Clock.Advance(TimeSpan.FromSeconds(1));
        // Expired: the key is free again, even for a different body.
        ((int)(await Pay(_loanId.Value, _key, Payment.Replace("100.00", "101.00"))).StatusCode).Should().Be(200);
        _host.ApplyPayment.Received(2).Handle(Arg.Any<IApplyPayment.Command>());
    }

    [Fact]
    public async Task concurrent_requests_with_one_key_run_the_use_case_once()
    {
        const int threads = 8;
        _host.ApplyPayment.Handle(Arg.Any<IApplyPayment.Command>()).Returns(_ =>
        {
            Thread.Sleep(50);
            return AnApplication();
        });
        using var start = new ManualResetEventSlim();
        var tasks = Enumerable.Range(0, threads).Select(_ => Task.Run(async () =>
        {
            start.Wait();
            var response = await Pay(_loanId.Value, _key, Payment);
            return (Status: (int)response.StatusCode, Body: await response.Content.ReadAsStringAsync());
        })).ToArray();
        start.Set();
        var results = await Task.WhenAll(tasks);

        results.Should().OnlyContain(r => r.Status == 200);
        results.Select(r => r.Body).Distinct().Should().HaveCount(1);
        _host.ApplyPayment.Received(1).Handle(Arg.Any<IApplyPayment.Command>());
    }
}
