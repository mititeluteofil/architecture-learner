using System.Net;
using FluentAssertions;
using LoanServicing.LoanApplication.Port.In;
using LoanServicing.LoanDomain.Error;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace LoanServicing.LoanAdapterWeb.Tests;

/// <summary>One test per row of the ADR-0014 mapping table, plus the inputs that never reach the domain.</summary>
public sealed class ProblemDetailsAdviceTests : IDisposable
{
    private const string Loan = "0190a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b";

    /// <summary>A money value reaches the domain through the originate request, the only route that still takes one.</summary>
    private const string Originate =
        "{\"borrowerId\":\"0190a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b\",\"principal\":{\"amount\":\"10.00\",\"currency\":\"EUR\"},"
        + "\"annualInterestRatePercent\":\"12\",\"termMonths\":3,\"firstDueDate\":\"2030-02-01\"}";

    private readonly WebTestSupport _web = new();

    public void Dispose() => _web.Dispose();

    private static async Task AssertProblem(HttpResponseMessage response, int status, string type, string code)
    {
        ((int)response.StatusCode).Should().Be(status);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        var json = await WebTestSupport.Json(response);
        json.GetProperty("type").GetString().Should().Be(type);
        json.GetProperty("status").GetInt32().Should().Be(status);
        json.GetProperty("code").GetString().Should().Be(code);
    }

    private Task<HttpResponseMessage> Post(string body) => _web.Post("/v1/loans", body, _web.Key);

    [Fact]
    public async Task loan_not_found_is_404()
    {
        _web.GetLoan.Execute(Arg.Any<IGetLoan.Command>()).Throws(new LoanNotFound("nope"));
        await AssertProblem(await _web.Get($"/v1/loans/{Loan}"), 404, "/problems/loan-not-found", "loan-not-found");
    }

    [Fact]
    public async Task illegal_transition_is_409()
    {
        _web.ActivateLoan.Execute(Arg.Any<IActivateLoan.Command>()).Throws(new IllegalTransition("ACTIVE", "ACTIVE"));
        await AssertProblem(await _web.Post($"/v1/loans/{Loan}/activation"), 409, "/problems/illegal-transition", "illegal-transition");
    }

    [Fact]
    public async Task currency_mismatch_is_422()
    {
        _web.ActivateLoan.Execute(Arg.Any<IActivateLoan.Command>()).Throws(new CurrencyMismatch("USD vs EUR"));
        await AssertProblem(await _web.Post($"/v1/loans/{Loan}/activation"), 422, "/problems/unprocessable-amount", "currency-mismatch");
    }

    [Fact]
    public async Task invalid_amount_is_422()
    {
        _web.ActivateLoan.Execute(Arg.Any<IActivateLoan.Command>()).Throws(new InvalidAmount("Payment must be positive"));
        await AssertProblem(await _web.Post($"/v1/loans/{Loan}/activation"), 422, "/problems/unprocessable-amount", "invalid-amount");
    }

    [Fact]
    public async Task the_removed_payment_route_is_410_with_a_pointer_to_payments_service()
    {
        await AssertProblem(await _web.Post($"/v1/loans/{Loan}/payments"), 410, "/problems/payments-moved", "payments-moved");

        HttpResponseMessage response = await _web.Post($"/v1/loans/{Loan}/payments", "{\"anything\":true}", _web.Key);

        response.StatusCode.Should().Be(HttpStatusCode.Gone);
        (await WebTestSupport.Json(response)).GetProperty("replacement").GetString().Should().Be("POST /v1/payments");
    }

    [Fact]
    public async Task negative_amount_is_rejected_by_the_domain_value_object_with_422()
    {
        await AssertProblem(await Post(Originate.Replace("10.00", "-5.00")), 422, "/problems/unprocessable-amount", "invalid-amount");
    }

    [Fact]
    public async Task over_precise_amount_is_422()
    {
        await AssertProblem(await Post(Originate.Replace("10.00", "10.001")), 422, "/problems/unprocessable-amount", "invalid-amount");
    }

    [Fact]
    public async Task a_failed_request_is_not_stored_so_the_key_can_be_retried()
    {
        _web.CloseLoan.Execute(Arg.Any<ICloseLoan.Command>()).Throws(new IllegalTransition("DRAFT", "CLOSED"));

        // a failure is not stored: the retry runs the use case again instead of replaying
        await AssertProblem(await _web.Post($"/v1/loans/{Loan}/closure", key: _web.Key), 409, "/problems/illegal-transition", "illegal-transition");
        await AssertProblem(await _web.Post($"/v1/loans/{Loan}/closure", key: _web.Key), 409, "/problems/illegal-transition", "illegal-transition");
        _web.CloseLoan.Received(2).Execute(Arg.Any<ICloseLoan.Command>());
    }

    [Fact]
    public async Task numeric_amount_is_400()
    {
        await AssertProblem(await Post(Originate.Replace("\"10.00\"", "10.00")), 400, "/problems/validation", "validation");
    }

    [Fact]
    public async Task exponent_amount_is_400()
    {
        await AssertProblem(await Post(Originate.Replace("10.00", "1E+999999999")), 400, "/problems/validation", "validation");
    }

    [Fact]
    public async Task non_v7_loan_id_is_400()
    {
        await AssertProblem(await _web.Get($"/v1/loans/{Guid.NewGuid()}"), 400, "/problems/validation", "validation");
    }

    [Fact]
    public async Task malformed_loan_id_is_400()
    {
        await AssertProblem(await _web.Get("/v1/loans/not-a-uuid"), 400, "/problems/validation", "validation");
    }

    [Fact]
    public async Task unknown_currency_is_400()
    {
        await AssertProblem(await Post(Originate.Replace("EUR", "ZZZ")), 400, "/problems/validation", "validation");
    }

    [Fact]
    public async Task lowercase_currency_is_400()
    {
        await AssertProblem(await Post(Originate.Replace("EUR", "eur")), 400, "/problems/validation", "validation");
    }

    [Fact]
    public async Task malformed_json_is_400()
    {
        await AssertProblem(await Post("{"), 400, "/problems/validation", "validation");
    }

    [Fact]
    public async Task blank_idempotency_key_is_400()
    {
        (int status, string? contentType, string body) = await _web.PostWithEmptyKey($"/v1/loans/{Loan}/activation");

        status.Should().Be(400);
        contentType.Should().Be("application/problem+json");
        var json = System.Text.Json.JsonDocument.Parse(body).RootElement;
        json.GetProperty("type").GetString().Should().Be("/problems/validation");
        json.GetProperty("code").GetString().Should().Be("validation");
        _web.ActivateLoan.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task unexpected_failure_is_500_without_leaking_the_message()
    {
        _web.GetLoan.Execute(Arg.Any<IGetLoan.Command>()).Throws(new InvalidOperationException("secret internals"));

        HttpResponseMessage response = await _web.Get($"/v1/loans/{Loan}");

        await AssertProblem(response, 500, "/problems/internal-error", "internal-error");
        (await WebTestSupport.Json(await _web.Get($"/v1/loans/{Loan}"))).GetProperty("detail").GetString().Should().Be("An unexpected error occurred");
    }
}
