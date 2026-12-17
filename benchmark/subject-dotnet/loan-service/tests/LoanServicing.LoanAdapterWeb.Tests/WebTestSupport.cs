using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using LoanServicing.LoanApplication.Port.In;
using LoanServicing.LoanApplication.Port.Out;
using LoanServicing.LoanDomain.Model;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Primitives;
using NSubstitute;

namespace LoanServicing.LoanAdapterWeb.Tests;

/// <summary>
/// The web adapter on a TestServer, with the use cases replaced by NSubstitute ports and a trivial map-backed
/// idempotency store. One instance per test, so the store (and the key) are fresh.
/// </summary>
internal sealed class WebTestSupport : IDisposable
{
    private readonly IHost _host;
    private readonly TestServer _server;

    internal WebTestSupport()
    {
        _host = new HostBuilder()
            .ConfigureWebHost(web => web
                .UseTestServer()
                .ConfigureServices(services =>
                {
                    services.AddLoanWebAdapter();
                    services.AddSingleton(OriginateLoan);
                    services.AddSingleton(GetLoan);
                    services.AddSingleton(ActivateLoan);
                    services.AddSingleton(CloseLoan);
                    services.AddSingleton(ApplyPayment);
                    services.AddSingleton(EvaluateDelinquency);
                    services.AddSingleton<IIdempotencyStore>(new MapBackedStore());
                })
                .Configure(app => app.UseLoanWebAdapter()))
            .Build();
        _host.Start();
        Client = _host.GetTestClient();
        _server = _host.GetTestServer();
    }

    internal IOriginateLoan OriginateLoan { get; } = Substitute.For<IOriginateLoan>();

    internal IGetLoan GetLoan { get; } = Substitute.For<IGetLoan>();

    internal IActivateLoan ActivateLoan { get; } = Substitute.For<IActivateLoan>();

    internal ICloseLoan CloseLoan { get; } = Substitute.For<ICloseLoan>();

    internal IApplyPayment ApplyPayment { get; } = Substitute.For<IApplyPayment>();

    internal IEvaluateDelinquency EvaluateDelinquency { get; } = Substitute.For<IEvaluateDelinquency>();

    internal HttpClient Client { get; }

    /// <summary>A fresh key per test, as in the Java tests.</summary>
    internal string Key { get; } = Guid.NewGuid().ToString();

    internal static Loan DraftLoan() => Loan.Originate(
        LoanId.NewId(),
        new BorrowerId(Guid.NewGuid()),
        new Money(1000.00m, Currency.GetInstance("EUR")),
        new InterestRate(12m),
        new Term(12),
        new DateOnly(2030, 2, 1));

    internal Task<HttpResponseMessage> Post(string path, string? body = null, string? key = null, string contentType = "application/json")
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path);
        if (body is not null)
        {
            request.Content = new StringContent(body, Encoding.UTF8);
            request.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(contentType);
        }

        if (key is not null)
        {
            request.Headers.TryAddWithoutValidation("Idempotency-Key", key);
        }

        return Client.SendAsync(request);
    }

    /// <summary>
    /// A POST whose <c>Idempotency-Key</c> header is present and empty. <c>HttpClient</c> and the TestServer drop an
    /// empty header, so the request is built on the server's own context.
    /// </summary>
    internal async Task<(int Status, string? ContentType, string Body)> PostWithEmptyKey(string path)
    {
        HttpContext context = await _server.SendAsync(c =>
        {
            c.Request.Method = "POST";
            c.Request.Path = path;
            ((IDictionary<string, StringValues>)c.Request.Headers).Add("Idempotency-Key", new StringValues(string.Empty));
        });
        using var reader = new StreamReader(context.Response.Body);
        return (context.Response.StatusCode, context.Response.ContentType, await reader.ReadToEndAsync());
    }

    internal Task<HttpResponseMessage> Get(string path) => Client.GetAsync(path);

    internal static async Task<JsonElement> Json(HttpResponseMessage response)
    {
        string text = await response.Content.ReadAsStringAsync();
        return JsonDocument.Parse(text).RootElement.Clone();
    }

    /// <summary>The argument of the single call made to a substitute.</summary>
    internal static T Captured<T>(object substitute) =>
        (T)substitute.ReceivedCalls().Single().GetArguments()[0]!;

    public void Dispose()
    {
        Client.Dispose();
        _host.Dispose();
    }

    private sealed class MapBackedStore : IIdempotencyStore
    {
        private readonly ConcurrentDictionary<string, IIdempotencyStore.StoredResponse> _map = new();

        public IIdempotencyStore.StoredResponse ComputeIfAbsent(string key, Func<IIdempotencyStore.StoredResponse> action) =>
            _map.GetOrAdd(key, _ => action());
    }
}
