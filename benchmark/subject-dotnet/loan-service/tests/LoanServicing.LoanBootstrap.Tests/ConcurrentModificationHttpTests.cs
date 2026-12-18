using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using LoanServicing.LoanApplication.Port.Out;
using LoanServicing.LoanDomain.Model;
using Microsoft.Extensions.DependencyInjection;

namespace LoanServicing.LoanBootstrap.Tests;

/// <summary>ADR-0019 over HTTP: a lost race is a 409 Problem Details, and retried parallel payments lose nothing.</summary>
public sealed class ConcurrentModificationHttpTests : IDisposable
{
    /// <summary>
    /// A foreign-currency payment asks for a rate after the loan is loaded and before it is saved. The hook runs
    /// another payment in that gap, which makes the outer save deterministically stale.
    /// </summary>
    private sealed class RacingRates : IExchangeRates
    {
        private Action? _hook;

        internal void Set(Action hook) => Volatile.Write(ref _hook, hook);

        public decimal? Rate(Currency from, Currency to)
        {
            Interlocked.Exchange(ref _hook, null)?.Invoke();
            return 1m;
        }
    }

    private readonly RacingRates _rates = new();
    private readonly LoanServiceFactory _factory;
    private readonly HttpClient _client;
    private readonly HttpClient _blocking;

    public ConcurrentModificationHttpTests()
    {
        _factory = new LoanServiceFactory(services: services => services.AddSingleton<IExchangeRates>(_rates));
        _client = _factory.CreateClient();
        // The hook runs on a request thread and must make a synchronous call.
        _blocking = new HttpClient { BaseAddress = _client.BaseAddress };
    }

    public void Dispose()
    {
        _blocking.Dispose();
        _client.Dispose();
        _factory.Dispose();
    }

    private static HttpRequestMessage Request(string path, string? key, string? body)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path);
        if (body is not null)
        {
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        }

        if (key is not null)
        {
            request.Headers.TryAddWithoutValidation("Idempotency-Key", key);
        }

        return request;
    }

    private static string Payment(string amount, string currency) => "{\"amount\":{\"amount\":\"" + amount + "\",\"currency\":\"" + currency + "\"}}";

    private static JsonElement Json(string text) => JsonDocument.Parse(text).RootElement.Clone();

    /// <summary>An ACTIVE EUR loan of 1000.00 over three months; returns its URL path.</summary>
    private async Task<string> ActiveLoan()
    {
        string originate = $$"""
            {"borrowerId":"{{Guid.NewGuid()}}","principal":{"amount":"1000.00","currency":"EUR"},
             "annualInterestRatePercent":"12","termMonths":3,"firstDueDate":"{{DateOnly.FromDateTime(DateTime.UtcNow).AddMonths(1):yyyy-MM-dd}}"}
            """;
        HttpResponseMessage created = await _client.SendAsync(Request("/v1/loans", Guid.NewGuid().ToString(), originate));
        string location = created.Headers.Location!.OriginalString;
        (await _client.SendAsync(Request(location + "/activation", null, null))).StatusCode.Should().Be(HttpStatusCode.OK);
        return location;
    }

    private async Task<decimal> TotalPaid(string location)
    {
        decimal total = 0m;
        JsonElement schedule = Json(await _client.GetStringAsync(location + "/schedule"));
        foreach (JsonElement installment in schedule.GetProperty("installments").EnumerateArray())
        {
            total += decimal.Parse(installment.GetProperty("principalPaid").GetProperty("amount").GetString()!, CultureInfo.InvariantCulture);
            total += decimal.Parse(installment.GetProperty("interestPaid").GetProperty("amount").GetString()!, CultureInfo.InvariantCulture);
        }

        return total;
    }

    [Fact]
    public async Task a_lost_race_is_409_problem_details_and_changes_nothing()
    {
        string location = await ActiveLoan();
        _rates.Set(() =>
        {
            using HttpResponseMessage inner = _blocking.Send(Request(location + "/payments", "inner-" + Guid.NewGuid(), Payment("100.00", "EUR")));
            inner.StatusCode.Should().Be(HttpStatusCode.OK);
        });

        HttpResponseMessage lost = await _client.SendAsync(Request(location + "/payments", "outer-" + Guid.NewGuid(), Payment("10.00", "USD")));

        lost.StatusCode.Should().Be(HttpStatusCode.Conflict);
        lost.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        JsonElement problem = Json(await lost.Content.ReadAsStringAsync());
        problem.GetProperty("type").GetString().Should().Be("/problems/concurrent-modification");
        problem.GetProperty("status").GetInt32().Should().Be(409);
        problem.GetProperty("code").GetString().Should().Be("concurrent-modification");
        // Only the winner's 100.00 is stored.
        (await TotalPaid(location)).Should().Be(100.00m);
    }

    [Fact]
    public async Task parallel_payments_retried_on_409_leave_the_right_balance()
    {
        string location = await ActiveLoan();
        const int payers = 6;
        Task[] tasks = Enumerable.Range(0, payers).Select(_ => Task.Run(async () =>
        {
            string key = "parallel-" + Guid.NewGuid();
            for (int attempt = 0; attempt < 100; attempt++)
            {
                HttpStatusCode status = (await _client.SendAsync(Request(location + "/payments", key, Payment("20.00", "EUR")))).StatusCode;
                if (status == HttpStatusCode.OK)
                {
                    return;
                }

                status.Should().Be(HttpStatusCode.Conflict);
            }

            throw new InvalidOperationException("payment never went through");
        })).ToArray();
        await Task.WhenAll(tasks);

        (await TotalPaid(location)).Should().Be(120.00m);
        JsonElement loan = Json(await _client.GetStringAsync(location));
        decimal principalPaid = 1000.00m - decimal.Parse(loan.GetProperty("outstanding").GetProperty("amount").GetString()!, CultureInfo.InvariantCulture);
        principalPaid.Should().BePositive().And.BeLessThan(120.00m);
    }
}
