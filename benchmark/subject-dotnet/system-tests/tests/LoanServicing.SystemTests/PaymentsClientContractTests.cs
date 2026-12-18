using System.Text;
using System.Text.Json.Nodes;
using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace LoanServicing.SystemTests;

/// <summary>
/// The consumer side of payments-service's HTTP contracts (ADR-0025): a stub server answers exactly what the contracts'
/// responses say (the example side of every matched value), and the client must work against it. The contracts are
/// the same files the producer's verification tests replay.
/// </summary>
public sealed class PaymentsClientContractTests(PaymentsClientContractTests.Stub stub) : IClassFixture<PaymentsClientContractTests.Stub>
{
    private const string PactFile = "payments-client-payments-service.json";

    private static JsonArray Interactions() =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "contracts", "pact", PactFile)))!["interactions"]!.AsArray();

    private static string RequestBody(string description) =>
        Interactions().First(i => i!["description"]!.GetValue<string>() == description)!["request"]!["body"]!["content"]!.ToJsonString();

    /// <summary>The stub server (<c>@BeforeAll</c> / <c>@AfterAll</c>).</summary>
    public sealed class Stub : IAsyncLifetime
    {
        private WebApplication? _app;

        internal PaymentsClient Client { get; private set; } = null!;

        public async Task InitializeAsync()
        {
            JsonArray interactions = Interactions();
            WebApplicationBuilder builder = WebApplication.CreateSlimBuilder();
            builder.Configuration["urls"] = "http://127.0.0.1:0";
            _app = builder.Build();
            _app.Run(async context =>
            {
                string method = context.Request.Method;
                string path = context.Request.Path.Value!;
                string? sent = context.Request.Headers["Idempotency-Key"].FirstOrDefault();
                await new StreamReader(context.Request.Body).ReadToEndAsync();
                JsonNode? match = interactions.FirstOrDefault(i =>
                    i!["request"]!["method"]!.GetValue<string>() == method
                    && i["request"]!["path"]!.GetValue<string>() == path
                    && SameKey(i["request"]!, sent));
                if (match is null)
                {
                    context.Response.StatusCode = 404;
                    return;
                }

                JsonNode response = match["response"]!;
                context.Response.StatusCode = response["status"]!.GetValue<int>();
                if (response["headers"] is JsonObject headers)
                {
                    foreach ((string name, JsonNode? values) in headers)
                    {
                        context.Response.Headers[name] = values!.AsArray().Select(v => v!.GetValue<string>()).ToArray();
                    }
                }

                if (response["body"]?["content"] is { } body)
                {
                    await context.Response.Body.WriteAsync(Encoding.UTF8.GetBytes(body.ToJsonString()));
                }
            });
            await _app.StartAsync();
            string address = _app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
            Client = new PaymentsClient(address);
        }

        public async Task DisposeAsync()
        {
            if (_app is not null)
            {
                await _app.DisposeAsync();
            }
        }

        /// <summary>Two contracts share POST /v1/payments; their requests differ by Idempotency-Key.</summary>
        private static bool SameKey(JsonNode request, string? sent) =>
            request["headers"]?["Idempotency-Key"] is not { } expected || expected.AsArray()[0]!.GetValue<string>() == sent;
    }

    [Fact]
    public async Task aPaymentIsAcceptedWithALocationAndTheAwaitingLoanStatus()
    {
        PaymentsClient.Accepted accepted = await stub.Client.Submit("contract-key-1", RequestBody("post_payment_accepted"));

        accepted.Status.Should().Be("AWAITING_LOAN");
        accepted.Location.Should().StartWith("/v1/payments/");
        accepted.Id.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task aCompletedPaymentIsRead()
    {
        JsonNode? payment = await stub.Client.Find("0190a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5c");

        payment.Should().NotBeNull();
        payment!["status"]!.GetValue<string>().Should().Be("COMPLETED");
    }

    [Fact]
    public async Task anUnknownPaymentIsNotFound() =>
        (await stub.Client.Find("0190a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a99")).Should().BeNull();

    [Fact]
    public async Task aNegativeAmountIsAProblem() =>
        (await stub.Client.SubmitStatus("contract-key-2", RequestBody("post_payment_negative_amount"))).Should().Be(422);
}
