using System.Text;
using System.Text.Json;
using LoanServicing.Payments.Application.Port.In;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace LoanServicing.Payments.Adapter.Web.Tests;

/// <summary>
/// The web slice: only the web adapter, with substituted use cases (a @WebMvcTest equivalent). On a TestServer by
/// default, or on Kestrel with a free port when a real HTTP endpoint is needed (pact verification).
/// </summary>
public class PaymentsWebTestHost : IDisposable
{
    private readonly WebApplication _app;

    public PaymentsWebTestHost(bool kestrel = false)
    {
        var builder = WebApplication.CreateBuilder();
        if (kestrel)
        {
            builder.WebHost.UseUrls("http://127.0.0.1:0");
        }
        else
        {
            builder.WebHost.UseTestServer();
        }

        builder.Services.AddSingleton(Receive);
        builder.Services.AddSingleton(Get);
        builder.Services.AddPaymentsWebAdapter();

        _app = builder.Build();
        _app.UseExceptionHandler();
        _app.MapControllers();
        _app.StartAsync().GetAwaiter().GetResult();
        if (kestrel)
        {
            BaseUri = new Uri(_app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!
                .Addresses.First());
            Client = new HttpClient { BaseAddress = BaseUri };
        }
        else
        {
            BaseUri = new Uri("http://localhost");
            Client = _app.GetTestClient();
        }
    }

    public HttpClient Client { get; }

    public Uri BaseUri { get; }

    public IReceivePayment Receive { get; } = Substitute.For<IReceivePayment>();

    public IGetPayment Get { get; } = Substitute.For<IGetPayment>();

    public static string PaymentJson(string loanId, string amount, string currency) =>
        $$"""
        {"loanId":"{{loanId}}","amount":{"amount":"{{amount}}","currency":"{{currency}}"},"receivedOn":"2030-01-15"}
        """;

    public Task<HttpResponseMessage> Post(string body, string? idempotencyKey = "k")
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/v1/payments")
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };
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
        GC.SuppressFinalize(this);
    }
}
