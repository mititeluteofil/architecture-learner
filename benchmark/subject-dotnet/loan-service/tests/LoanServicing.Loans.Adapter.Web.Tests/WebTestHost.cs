using System.Text;
using System.Text.Json;
using LoanServicing.Loans.Adapter.Web.Idempotency;
using LoanServicing.Loans.Application.Port.In;
using LoanServicing.Loans.Domain.Model;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace LoanServicing.Loans.Adapter.Web.Tests;

/// <summary>The web slice: only the web adapter on a TestServer, with substituted use cases (a @WebMvcTest equivalent).</summary>
public sealed class WebTestHost : IDisposable
{
    public static readonly Currency Eur = Currency.GetInstance("EUR");

    private readonly WebApplication _app;

    public WebTestHost()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddSingleton(Originate);
        builder.Services.AddSingleton(GetLoan);
        builder.Services.AddSingleton(Activate);
        builder.Services.AddSingleton(ApplyPayment);
        builder.Services.AddSingleton(Close);
        builder.Services.AddSingleton(Evaluate);
        builder.Services.AddSingleton<IIdempotencyStore>(new InMemoryIdempotencyStore(TimeProvider.System));
        builder.Services.AddLoanWebAdapter();

        _app = builder.Build();
        _app.UseExceptionHandler();
        _app.MapControllers();
        _app.StartAsync().GetAwaiter().GetResult();
        Client = _app.GetTestClient();
    }

    public HttpClient Client { get; }

    public IOriginateLoan Originate { get; } = Substitute.For<IOriginateLoan>();

    public IGetLoan GetLoan { get; } = Substitute.For<IGetLoan>();

    public IActivateLoan Activate { get; } = Substitute.For<IActivateLoan>();

    public IApplyPayment ApplyPayment { get; } = Substitute.For<IApplyPayment>();

    public ICloseLoan Close { get; } = Substitute.For<ICloseLoan>();

    public IEvaluateDelinquency Evaluate { get; } = Substitute.For<IEvaluateDelinquency>();

    public static Loan DraftLoan() =>
        Loan.Originate(LoanId.NewId(), new BorrowerId(Guid.NewGuid()), new Money(1250m, Eur),
            new InterestRate(5m), new Term(3), new DateOnly(2030, 1, 1));

    public static string OriginateJson(string amount) =>
        $$"""
        {"borrowerId":"{{Guid.NewGuid()}}","principal":{"amount":"{{amount}}","currency":"EUR"},
         "annualInterestRatePercent":5,"termMonths":3,"firstDueDate":"2030-01-01"}
        """;

    public static string PaymentJson(string amount) =>
        $$$"""
        {"amount":{"amount":"{{{amount}}}","currency":"EUR"}}
        """;

    public Task<HttpResponseMessage> Post(string path, string? body = null, string? idempotencyKey = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path);
        if (body is not null)
        {
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        }

        if (idempotencyKey is not null)
        {
            request.Headers.Add("Idempotency-Key", idempotencyKey);
        }

        return Client.SendAsync(request);
    }

    public static async Task<JsonElement> ReadJson(HttpResponseMessage response)
    {
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.Clone();
    }

    public void Dispose()
    {
        Client.Dispose();
        _app.StopAsync().GetAwaiter().GetResult();
        _app.DisposeAsync().AsTask().GetAwaiter().GetResult();
    }
}
