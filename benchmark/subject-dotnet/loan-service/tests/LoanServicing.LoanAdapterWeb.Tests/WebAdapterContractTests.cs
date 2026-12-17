using System.Net;
using System.Text;
using FluentAssertions;
using LoanServicing.LoanApplication.Port.In;
using LoanServicing.LoanDomain.Model;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace LoanServicing.LoanAdapterWeb.Tests;

/// <summary>.NET only: the places where the port to ASP.NET could drift from Spring MVC and Jackson.</summary>
public sealed class WebAdapterContractTests : IDisposable
{
    private const string LoanText = "0190a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b";

    private const string Originate =
        "{\"borrowerId\":\"0b8c9a52-6f0d-4d4e-9a3e-1f2c3d4e5f60\",\"principal\":{\"amount\":\"1000.00\",\"currency\":\"EUR\"},"
        + "\"annualInterestRatePercent\":\"12\",\"termMonths\":12,\"firstDueDate\":\"2030-02-01\"}";

    private readonly WebTestSupport _web = new();

    public void Dispose() => _web.Dispose();

    private async Task<(int Status, string? Detail)> Originated(string body)
    {
        _web.OriginateLoan.Execute(Arg.Any<IOriginateLoan.Command>()).Returns(WebTestSupport.DraftLoan());
        HttpResponseMessage response = await _web.Post("/v1/loans", body, _web.Key);
        var json = await WebTestSupport.Json(response);
        return ((int)response.StatusCode, json.TryGetProperty("detail", out var detail) ? detail.GetString() : null);
    }

    [Theory]
    [InlineData("\"borrowerId\":\"0b8c9a52-6f0d-4d4e-9a3e-1f2c3d4e5f60\",")]
    [InlineData("\"firstDueDate\":\"2030-02-01\"")]
    [InlineData("\"termMonths\":12,")]
    public async Task a_missing_required_member_is_400_not_a_default_value(string member)
    {
        (int status, string? detail) = await Originated(Originate.Replace(member, string.Empty).Replace(",}", "}"));

        status.Should().Be(400);
        detail.Should().Be("Invalid request content.");
        _web.OriginateLoan.ReceivedCalls().Should().BeEmpty();
    }

    [Theory]
    [InlineData("\"borrowerId\":\"0b8c9a52-6f0d-4d4e-9a3e-1f2c3d4e5f60\"", "\"borrowerId\":null")]
    [InlineData("\"firstDueDate\":\"2030-02-01\"", "\"firstDueDate\":null")]
    [InlineData("\"borrowerId\":\"0b8c9a52-6f0d-4d4e-9a3e-1f2c3d4e5f60\"", "\"borrowerId\":\"\"")]
    [InlineData("\"firstDueDate\":\"2030-02-01\"", "\"firstDueDate\":\" \"")]
    public async Task a_null_or_empty_uuid_or_date_is_400(string from, string to)
    {
        (int status, _) = await Originated(Originate.Replace(from, to));

        status.Should().Be(400);
        _web.OriginateLoan.ReceivedCalls().Should().BeEmpty();
    }

    [Theory]
    [InlineData("\"firstDueDate\":\"2030-02-30\"")]
    [InlineData("\"firstDueDate\":\"30-02-2030\"")]
    [InlineData("\"firstDueDate\":\"+12030-02-01\"")]
    [InlineData("\"firstDueDate\":true")]
    [InlineData("\"borrowerId\":\"{0b8c9a52-6f0d-4d4e-9a3e-1f2c3d4e5f60}\"")]
    [InlineData("\"borrowerId\":\"0b8c9a526f0d4d4e9a3e1f2c3d4e5f60\"")]
    [InlineData("\"termMonths\":true")]
    [InlineData("\"termMonths\":\"twelve\"")]
    [InlineData("\"termMonths\":361")]
    [InlineData("\"termMonths\":0")]
    public async Task values_jackson_refuses_are_400(string member)
    {
        string name = member[..member.IndexOf(':')];
        string body = System.Text.RegularExpressions.Regex.Replace(Originate, Regex(name) + ":[^,}]*", member);

        (int status, _) = await Originated(body);

        status.Should().Be(400);
    }

    [Theory]
    [InlineData("\"termMonths\":\"12\"")]
    [InlineData("\"termMonths\":12.0")]
    [InlineData("\"termMonths\":12.9")]
    [InlineData("\"firstDueDate\":\"2030-02-01T10:15:30\"")]
    [InlineData("\"firstDueDate\":\"2030-02-01T10:15:30Z\"")]
    [InlineData("\"firstDueDate\":[2030,2,1]")]
    [InlineData("\"borrowerId\":\"0B8C9A52-6F0D-4D4E-9A3E-1F2C3D4E5F60\"")]
    [InlineData("\"borrowerId\":\"C4yaUm8NTU6aPh8sPU5fYA==\"")]
    public async Task coercions_jackson_accepts_are_kept(string member)
    {
        string name = member[..member.IndexOf(':')];
        string body = System.Text.RegularExpressions.Regex.Replace(Originate, Regex(name) + ":[^,}]*", member);

        (int status, string? detail) = await Originated(body);

        (status, detail).Should().Be((201, null));
    }

    [Fact]
    public async Task property_names_are_case_sensitive()
    {
        (int status, _) = await Originated(Originate.Replace("\"borrowerId\"", "\"BorrowerId\""));

        status.Should().Be(400);
    }

    [Fact]
    public async Task an_empty_or_line_feed_ended_currency_is_400()
    {
        (await Originated(Originate.Replace("EUR", string.Empty))).Status.Should().Be(400);
        (await Originated(Originate.Replace("EUR", "EUR\\n"))).Status.Should().Be(400);
    }

    [Fact]
    public async Task an_amount_of_33_digits_is_never_rounded()
    {
        (int status, string? detail) = await Originated(Originate.Replace("1000.00", "123456789012345.123456789012345678"));

        status.Should().Be(422);
        detail.Should().Be("Amount 123456789012345.123456789012345678 has more than 2 decimals for EUR");
    }

    [Fact]
    public async Task an_amount_of_33_digits_with_only_zeros_in_the_fraction_is_the_same_amount()
    {
        (int status, _) = await Originated(Originate.Replace("1000.00", "123456789012345.000000000000000000"));

        status.Should().Be(201);
        WebTestSupport.Captured<IOriginateLoan.Command>(_web.OriginateLoan).Principal.Amount.Should().Be(123456789012345.00m);
    }

    [Fact]
    public async Task a_negative_amount_of_33_digits_says_negative()
    {
        (int status, string? detail) = await Originated(Originate.Replace("1000.00", "-123456789012345.123456789012345678"));

        status.Should().Be(422);
        detail.Should().Be("Amount must not be negative: -123456789012345.123456789012345678");
    }

    [Fact]
    public async Task a_very_small_amount_is_printed_like_a_big_decimal()
    {
        (int status, string? detail) = await Originated(Originate.Replace("1000.00", "0.000000000000000001"));

        status.Should().Be(422);
        detail.Should().Be("Amount 1E-18 has more than 2 decimals for EUR");
    }

    [Fact]
    public async Task an_unknown_member_neither_fails_nor_changes_the_idempotency_hash()
    {
        _web.OriginateLoan.Execute(Arg.Any<IOriginateLoan.Command>()).Returns(WebTestSupport.DraftLoan());
        (await _web.Post("/v1/loans", Originate, _web.Key)).StatusCode.Should().Be(HttpStatusCode.Created);

        HttpResponseMessage replay = await _web.Post("/v1/loans", Originate.Replace("{\"borrowerId\"", "{\"extra\":{\"a\":1},\"borrowerId\""), _web.Key);

        replay.StatusCode.Should().Be(HttpStatusCode.Created);
        _web.OriginateLoan.Received(1).Execute(Arg.Any<IOriginateLoan.Command>());
    }

    [Fact]
    public async Task the_content_types_are_exactly_json_and_problem_json()
    {
        Loan loan = WebTestSupport.DraftLoan();
        _web.GetLoan.Execute(Arg.Any<IGetLoan.Command>()).Returns(loan);

        HttpResponseMessage ok = await _web.Get($"/v1/loans/{loan.Id}");
        HttpResponseMessage problem = await _web.Get("/v1/loans/not-a-uuid");

        ok.Content.Headers.ContentType!.ToString().Should().Be("application/json");
        problem.Content.Headers.ContentType!.ToString().Should().Be("application/problem+json");
    }

    [Fact]
    public async Task a_problem_goes_out_as_json_when_the_client_accepts_only_that()
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "/v1/loans/not-a-uuid");
        request.Headers.TryAddWithoutValidation("Accept", "application/json");

        HttpResponseMessage response = await _web.Client.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        response.Content.Headers.ContentType!.ToString().Should().Be("application/json");
    }

    [Fact]
    public async Task the_problem_has_its_members_in_the_order_of_spring_and_the_instance_is_the_path()
    {
        _web.GetLoan.Execute(Arg.Any<IGetLoan.Command>()).Throws(new LoanServicing.LoanDomain.Error.LoanNotFound("Loan x not found"));

        string text = await (await _web.Get($"/v1/loans/{LoanText}")).Content.ReadAsStringAsync();

        text.Should().Be(
            "{\"type\":\"/problems/loan-not-found\",\"title\":\"Not Found\",\"status\":404,\"detail\":\"Loan x not found\","
            + $"\"instance\":\"/v1/loans/{LoanText}\",\"code\":\"loan-not-found\"}}");
    }

    [Fact]
    public async Task an_unknown_currency_problem_has_no_detail()
    {
        string text = await (await _web.Post($"/v1/loans/{LoanText}/payments", "{\"amount\":{\"amount\":\"1.00\",\"currency\":\"ZZZ\"}}", _web.Key)).Content.ReadAsStringAsync();

        text.Should().NotContain("detail").And.Contain("\"code\":\"validation\"");
    }

    [Fact]
    public async Task the_path_is_matched_in_exact_case_and_without_a_trailing_slash()
    {
        HttpResponseMessage upper = await _web.Get($"/V1/loans/{LoanText}");
        HttpResponseMessage slash = await _web.Get($"/v1/loans/{LoanText}/");

        upper.StatusCode.Should().Be(HttpStatusCode.NotFound);
        slash.StatusCode.Should().Be(HttpStatusCode.NotFound);
        var json = await WebTestSupport.Json(slash);
        json.GetProperty("type").GetString().Should().Be("about:blank");
        json.GetProperty("title").GetString().Should().Be("Not Found");
        json.GetProperty("instance").GetString().Should().Be($"/v1/loans/{LoanText}/");
        json.TryGetProperty("code", out _).Should().BeFalse();
        _web.GetLoan.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task an_unknown_path_is_404_and_a_post_to_it_is_405_like_the_resource_handler_of_spring()
    {
        HttpResponseMessage get = await _web.Get("/nothing/here");
        HttpResponseMessage post = await _web.Post("/nothing/here", "{}");

        get.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await WebTestSupport.Json(get)).GetProperty("detail").GetString().Should().Be("No static resource nothing/here.");
        post.StatusCode.Should().Be(HttpStatusCode.MethodNotAllowed);
        post.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        post.Content.Headers.Allow.Should().Equal("GET", "HEAD");
    }

    [Fact]
    public async Task a_known_path_with_another_method_is_405_with_allow()
    {
        HttpResponseMessage response = await _web.Client.PutAsync("/v1/loans", new StringContent("{}", Encoding.UTF8, "application/json"));

        response.StatusCode.Should().Be(HttpStatusCode.MethodNotAllowed);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        response.Content.Headers.Allow.Should().Equal("POST");
        (await WebTestSupport.Json(response)).GetProperty("detail").GetString().Should().Be("Method 'PUT' is not supported.");
    }

    [Fact]
    public async Task another_media_type_is_415_and_no_media_type_is_415()
    {
        HttpResponseMessage text = await _web.Post("/v1/loans", Originate, _web.Key, "text/plain");
        var noType = new HttpRequestMessage(HttpMethod.Post, "/v1/loans") { Content = new ByteArrayContent(Encoding.UTF8.GetBytes(Originate)) };
        noType.Headers.TryAddWithoutValidation("Idempotency-Key", _web.Key);
        HttpResponseMessage none = await _web.Client.SendAsync(noType);

        text.StatusCode.Should().Be(HttpStatusCode.UnsupportedMediaType);
        (await WebTestSupport.Json(text)).GetProperty("detail").GetString().Should().Be("Content-Type 'text/plain' is not supported.");
        text.Headers.GetValues("Accept").Should().Equal("application/json");
        none.StatusCode.Should().Be(HttpStatusCode.UnsupportedMediaType);
        (await WebTestSupport.Json(none)).GetProperty("detail").GetString().Should().Be("Content-Type 'application/octet-stream' is not supported.");
        _web.OriginateLoan.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task an_operation_without_a_body_takes_any_media_type()
    {
        Loan loan = WebTestSupport.DraftLoan();
        _web.ActivateLoan.Execute(Arg.Any<IActivateLoan.Command>()).Returns(loan);

        (await _web.Post($"/v1/loans/{loan.Id}/activation", "ignored", contentType: "text/plain")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Theory]
    [InlineData("text/html", HttpStatusCode.NotAcceptable)]
    [InlineData("application/xml, text/plain", HttpStatusCode.NotAcceptable)]
    [InlineData("application/*+json", HttpStatusCode.NotAcceptable)]
    [InlineData("*/*", HttpStatusCode.OK)]
    [InlineData("application/*", HttpStatusCode.OK)]
    [InlineData("text/html, application/json;q=0.5", HttpStatusCode.OK)]
    public async Task the_accept_header_must_cover_json(string accept, HttpStatusCode expected)
    {
        Loan loan = WebTestSupport.DraftLoan();
        _web.GetLoan.Execute(Arg.Any<IGetLoan.Command>()).Returns(loan);
        var request = new HttpRequestMessage(HttpMethod.Get, $"/v1/loans/{loan.Id}");
        request.Headers.TryAddWithoutValidation("Accept", accept);

        HttpResponseMessage response = await _web.Client.SendAsync(request);

        response.StatusCode.Should().Be(expected);
        if (expected == HttpStatusCode.NotAcceptable)
        {
            response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        }
    }

    [Theory]
    [InlineData("0190a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b", true)]
    [InlineData("0190A1B2-C3D4-7E5F-8A9B-0C1D2E3F4A5B", true)]
    [InlineData("0-0-7000-0-0", true)]
    [InlineData("{0190a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b}", false)]
    [InlineData("0190a1b2c3d47e5f8a9b0c1d2e3f4a5b", false)]
    [InlineData("(0190a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b)", false)]
    [InlineData("0190a1b2-c3d4-7e5f-8a9b", false)]
    [InlineData("0190a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b-1", false)]
    [InlineData("0190a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5g", false)]
    [InlineData("", false)]
    public void the_loan_id_text_follows_java_uuid_from_string(string text, bool valid)
    {
        JavaUuid.TryParse(text, out Guid guid).Should().Be(valid);
        if (text == "0190a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b")
        {
            guid.Should().Be(Guid.Parse(text));
            guid.Version.Should().Be(7);
        }

        if (text == "0-0-7000-0-0")
        {
            guid.Version.Should().Be(7);
        }
    }

    private static string Regex(string quotedName) => System.Text.RegularExpressions.Regex.Escape(quotedName);
}
