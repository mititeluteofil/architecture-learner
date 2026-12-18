using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using LoanServicing.PaymentsApplication.Port.In;
using LoanServicing.PaymentsApplication.Port.Out;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NSubstitute;

namespace LoanServicing.PaymentsAdapterWeb.Tests;

/// <summary>
/// The web adapter on a TestServer, with the use cases replaced by NSubstitute ports and a trivial map-backed
/// idempotency store. One instance per test, so the store (and the key) are fresh.
/// </summary>
internal sealed class WebTestSupport : IDisposable
{
    private readonly IHost _host;

    internal WebTestSupport()
    {
        _host = new HostBuilder()
            .ConfigureWebHost(web => web
                .UseTestServer()
                .ConfigureServices(services =>
                {
                    services.AddPaymentsWebAdapter();
                    services.AddSingleton(ReceivePayment);
                    services.AddSingleton(GetPayment);
                    services.AddSingleton<IIdempotencyStore>(new MapBackedStore());
                })
                .Configure(app => app.UsePaymentsWebAdapter()))
            .Build();
        _host.Start();
        Client = _host.GetTestClient();
    }

    internal IReceivePayment ReceivePayment { get; } = Substitute.For<IReceivePayment>();

    internal IGetPayment GetPayment { get; } = Substitute.For<IGetPayment>();

    internal HttpClient Client { get; }

    /// <summary>A fresh key per test, as in the Java tests.</summary>
    internal string Key { get; } = Guid.NewGuid().ToString();

    internal Task<HttpResponseMessage> Post(string path, string? body = null, string? key = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path);
        if (body is not null)
        {
            request.Content = new StringContent(body, Encoding.UTF8);
            request.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/json");
        }

        if (key is not null)
        {
            request.Headers.TryAddWithoutValidation("Idempotency-Key", key);
        }

        return Client.SendAsync(request);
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
