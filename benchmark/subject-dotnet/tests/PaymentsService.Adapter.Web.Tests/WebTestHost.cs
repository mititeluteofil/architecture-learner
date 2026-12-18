using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using LoanServicing.PaymentsService.Application.Port.In;
using LoanServicing.PaymentsService.Application.Port.Out;
using LoanServicing.PaymentsService.Application.Testing;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace LoanServicing.PaymentsService.Adapter.Web.Tests;

/// <summary>
/// Counterpart of the Java slice setup (WebTestApplication + WebTestBeans): only the web adapter on a TestServer,
/// substitute use cases and the in-memory idempotency store.
/// </summary>
public sealed class WebTestHost : IDisposable
{
    public IReceivePayment ReceivePayment { get; } = Substitute.For<IReceivePayment>();
    public IGetPayment GetPayment { get; } = Substitute.For<IGetPayment>();
    public HttpClient Client { get; }

    private readonly WebApplication _app;

    public WebTestHost()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddPaymentsWebAdapter();
        builder.Services.AddSingleton(ReceivePayment);
        builder.Services.AddSingleton(GetPayment);
        builder.Services.AddSingleton<IIdempotencyStore>(
            new InMemoryIdempotencyStore(MutableClock.At("2026-03-01T10:00:00Z")));
        _app = builder.Build();
        _app.MapPaymentsWebAdapter();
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
