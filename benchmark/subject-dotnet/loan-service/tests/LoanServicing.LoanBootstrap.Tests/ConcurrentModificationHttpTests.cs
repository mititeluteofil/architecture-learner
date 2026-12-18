using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using LoanServicing.LoanApplication.Error;
using LoanServicing.LoanApplication.Port.In;
using LoanServicing.LoanApplication.Port.Out;
using LoanServicing.LoanDomain.Model;
using Microsoft.Extensions.DependencyInjection;

namespace LoanServicing.LoanBootstrap.Tests;

/// <summary>ADR-0019 against the real database: a lost race is a <see cref="ConcurrentModification"/> and changes nothing, and retried parallel payments lose nothing.</summary>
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

    private static readonly Currency Eur = Currency.GetInstance("EUR");
    private static readonly Currency Usd = Currency.GetInstance("USD");

    /// <summary>Payments no longer come in over HTTP since P6: they go through the use case the command handler runs.</summary>
    private void Pay(string location, string amount, Currency currency)
    {
        var id = new LoanId(Guid.Parse(location[(location.LastIndexOf('/') + 1)..]));
        _factory.Services.GetRequiredService<IApplyPayment>().Execute(new IApplyPayment.Command(
            id, PaymentId.NewId(), new Money(decimal.Parse(amount, CultureInfo.InvariantCulture), currency)));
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
    public async Task the_old_payment_route_is_410_and_changes_nothing()
    {
        string location = await ActiveLoan();

        HttpResponseMessage gone = await _client.SendAsync(Request(location + "/payments", "gone-" + Guid.NewGuid(), Payment("100.00", "EUR")));

        gone.StatusCode.Should().Be(HttpStatusCode.Gone);
        Json(await gone.Content.ReadAsStringAsync()).GetProperty("type").GetString().Should().Be("/problems/payments-moved");
        (await TotalPaid(location)).Should().Be(0m);
    }

    [Fact]
    public async Task a_lost_race_is_a_concurrent_modification_and_changes_nothing()
    {
        string location = await ActiveLoan();
        // Another thread, so the winner has its own transaction like a concurrent request would. The execution
        // context does not flow into it: otherwise it would join the ambient transaction of the outer payment.
        _rates.Set(() =>
        {
            Task winner;
            using (ExecutionContext.SuppressFlow())
            {
                winner = Task.Run(() => Pay(location, "100.00", Eur));
            }

            winner.GetAwaiter().GetResult();
        });

        FluentActions.Invoking(() => Pay(location, "10.00", Usd)).Should().Throw<ConcurrentModification>();

        // Only the winner's 100.00 is stored.
        (await TotalPaid(location)).Should().Be(100.00m);
    }

    [Fact]
    public async Task parallel_payments_retried_on_conflict_leave_the_right_balance()
    {
        string location = await ActiveLoan();
        const int payers = 6;
        Task[] tasks = Enumerable.Range(0, payers).Select(_ => Task.Run(() =>
        {
            for (int attempt = 0; attempt < 100; attempt++)
            {
                try
                {
                    Pay(location, "20.00", Eur);
                    return;
                }
                catch (ConcurrentModification)
                {
                    // Lost the race: try again.
                }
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
