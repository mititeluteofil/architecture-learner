using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using LoanServicing.LoanService.Application.Port.In;
using LoanServicing.LoanService.Application.Port.Out;
using LoanServicing.LoanService.Application.Testing;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace LoanServicing.LoanService.Adapter.Web.Tests;

/// <summary>
/// Counterpart of the Java slice setup (WebTestApplication + WebTestBeans): only the web adapter on a TestServer,
/// substitute use cases, a movable clock and the in-memory idempotency store.
/// </summary>
public sealed class WebTestHost : IDisposable
{
    public IOriginateLoan OriginateLoan { get; } = Substitute.For<IOriginateLoan>();
    public IGetLoan GetLoan { get; } = Substitute.For<IGetLoan>();
    public IActivateLoan ActivateLoan { get; } = Substitute.For<IActivateLoan>();
    public ICloseLoan CloseLoan { get; } = Substitute.For<ICloseLoan>();
    public IApplyPayment ApplyPayment { get; } = Substitute.For<IApplyPayment>();
    public IEvaluateDelinquency EvaluateDelinquency { get; } = Substitute.For<IEvaluateDelinquency>();
    public MutableClock Clock { get; } = new();
    public HttpClient Client { get; }

    private readonly WebApplication _app;

    public WebTestHost()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddLoanWebAdapter();
        builder.Services.AddSingleton(OriginateLoan);
        builder.Services.AddSingleton(GetLoan);
        builder.Services.AddSingleton(ActivateLoan);
        builder.Services.AddSingleton(CloseLoan);
        builder.Services.AddSingleton(ApplyPayment);
        builder.Services.AddSingleton(EvaluateDelinquency);
        builder.Services.AddSingleton<TimeProvider>(Clock);
        builder.Services.AddSingleton<IIdempotencyStore, InMemoryIdempotencyStore>();
        _app = builder.Build();
        _app.MapLoanWebAdapter();
        _app.StartAsync().GetAwaiter().GetResult();
        Client = _app.GetTestClient();
    }

    public Task<HttpResponseMessage> Send(HttpMethod method, string path, string? key = null, string? body = null)
    {
        var request = new HttpRequestMessage(method, path);
        if (key is not null)
        {
            request.Headers.Add("Idempotency-Key", key);
        }

        if (body is not null)
        {
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        }

        return Client.SendAsync(request);
    }

    public Task<HttpResponseMessage> Post(string path, string? key = null, string? body = null) =>
        Send(HttpMethod.Post, path, key, body);

    public Task<HttpResponseMessage> Get(string path) => Send(HttpMethod.Get, path);

    public static async Task<JsonNode> Json(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonNode>())!;

    public void Dispose()
    {
        Client.Dispose();
        _app.DisposeAsync().AsTask().GetAwaiter().GetResult();
    }
}
