using FluentAssertions;
using LoanServicing.LoanService.Application.Port.In;
using LoanServicing.LoanService.Domain.Error;
using LoanServicing.LoanService.Domain.Model;
using NSubstitute;

namespace LoanServicing.LoanService.Adapter.Web.Tests;

/// <summary>One test per row of the error mapping table (ADR-0014), plus the input mistakes that map to 400.</summary>
public sealed class ProblemDetailsTest : IDisposable
{
    /// <summary>Origination is the body-carrying POST with a required key; the cases below were first written for payments.</summary>
    private static readonly string Body = TestLoans.OriginateBody();

    private readonly WebTestHost _host = new();
    private readonly LoanId _loanId = LoanId.NewId();
    private readonly string _key = Guid.NewGuid().ToString();

    public void Dispose() => _host.Dispose();

    private Task<HttpResponseMessage> Pay(string? key, string body) => _host.Post("/v1/loans", key, body);

    private static async Task AssertProblem(HttpResponseMessage response, int status, string type, string code)
    {
        ((int)response.StatusCode).Should().Be(status);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        var json = await WebTestHost.Json(response);
        json["type"]!.GetValue<string>().Should().Be("/problems/" + type);
        json["code"]!.GetValue<string>().Should().Be(code);
        json["status"]!.GetValue<int>().Should().Be(status);
        json["title"]!.GetValue<string>().Should().NotBeEmpty();
    }

    [Fact]
    public async Task bean_validation_failure_is_400_validation()
    {
        await AssertProblem(await _host.Post("/v1/loans", "k", "{}"), 400, "validation", "validation");
        _host.OriginateLoan.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task malformed_amount_pattern_is_400_validation()
    {
        await AssertProblem(await Pay("k", Body.Replace("1200.00", "abc")), 400, "validation", "validation");
        _host.OriginateLoan.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task missing_idempotency_key_is_400_validation()
    {
        await AssertProblem(await Pay(null, Body), 400, "validation", "validation");
        _host.OriginateLoan.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task unreadable_json_is_400_validation() =>
        await AssertProblem(await Pay("k", "{not json"), 400, "validation", "validation");

    [Fact]
    public async Task numeric_amount_is_rejected_not_coerced_to_a_string()
    {
        await AssertProblem(await Pay("k", Body.Replace("\"1200.00\"", "1200.00")), 400, "validation", "validation");
        _host.OriginateLoan.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task bad_uuid_in_the_path_is_400_validation() =>
        await AssertProblem(await _host.Get("/v1/loans/not-a-uuid"), 400, "validation", "validation");

    [Fact]
    public async Task non_v7_loan_id_is_400_validation()
    {
        await AssertProblem(await _host.Get($"/v1/loans/{Guid.NewGuid()}"), 400, "validation", "validation");
        _host.GetLoan.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task unknown_currency_is_400_validation() =>
        await AssertProblem(await Pay("k", Body.Replace("EUR", "ZZZ")), 400, "validation", "validation");

    [Fact]
    public async Task domain_illegal_argument_is_400_validation()
    {
        _host.OriginateLoan.Handle(Arg.Any<IOriginateLoan.Command>())
            .Returns(_ => throw new ArgumentException("Payment dated before activation"));
        await AssertProblem(await Pay("k", Body), 400, "validation", "validation");
    }

    [Fact]
    public async Task loan_not_found_is_404()
    {
        _host.GetLoan.Handle(Arg.Any<IGetLoan.Command>()).Returns(_ => throw new LoanNotFound(_loanId.Value));
        await AssertProblem(await _host.Get($"/v1/loans/{_loanId}"), 404, "loan-not-found", "loan-not-found");
    }

    [Fact]
    public async Task illegal_transition_is_409()
    {
        _host.ActivateLoan.Handle(Arg.Any<IActivateLoan.Command>()).Returns(_ => throw new IllegalTransition("Active", "Active"));
        await AssertProblem(await _host.Post($"/v1/loans/{_loanId}/activation"), 409, "illegal-transition", "illegal-transition");
    }

    [Fact]
    public async Task currency_mismatch_is_422()
    {
        _host.OriginateLoan.Handle(Arg.Any<IOriginateLoan.Command>())
            .Returns(_ => throw new CurrencyMismatch(Currency.Of("EUR"), Currency.Of("USD")));
        await AssertProblem(await Pay("k", Body), 422, "unprocessable-amount", "currency-mismatch");
    }

    [Fact]
    public async Task invalid_amount_is_422()
    {
        _host.OriginateLoan.Handle(Arg.Any<IOriginateLoan.Command>())
            .Returns(_ => throw new InvalidAmount("Payment must be positive"));
        await AssertProblem(await Pay("k", Body), 422, "unprocessable-amount", "invalid-amount");
    }

    [Fact]
    public async Task too_many_decimals_pass_the_contract_and_are_answered_422()
    {
        await AssertProblem(await Pay("k", Body.Replace("1200.00", "1200.001")), 422, "unprocessable-amount", "invalid-amount");
        _host.OriginateLoan.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task key_reused_with_a_different_request_is_422()
    {
        _host.OriginateLoan.Handle(Arg.Any<IOriginateLoan.Command>()).Returns(TestLoans.Draft());
        ((int)(await Pay(_key, Body)).StatusCode).Should().Be(201);

        await AssertProblem(await Pay(_key, Body.Replace("1200.00", "1300.00")), 422, "idempotency-conflict", "idempotency-conflict");
    }
}
