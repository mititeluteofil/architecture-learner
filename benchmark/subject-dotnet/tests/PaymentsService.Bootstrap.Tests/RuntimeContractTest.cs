using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Configuration;

namespace LoanServicing.PaymentsService.Bootstrap.Tests;

/// <summary>infra/CONTRACT.md: <c>PORT</c> sets the port; <c>/health/live</c> and <c>/health/ready</c> return 200.</summary>
public class RuntimeContractTest
{
    private static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    [Fact]
    public async Task port_setting_sets_the_port_and_both_health_urls_answer_200()
    {
        var port = FreePort();
        // "--PORT=" stands in for the PORT environment variable, which a test cannot set per app.
        var app = PaymentsServiceApplication.Build([$"--PORT={port}"]);
        await app.StartAsync();
        try
        {
            using var client = new HttpClient { BaseAddress = new Uri($"http://localhost:{port}") };
            foreach (var path in new[] { "/health/live", "/health/ready" })
            {
                var response = await client.GetAsync(path);
                ((int)response.StatusCode).Should().Be(200, path);
                (await response.Content.ReadAsStringAsync()).Should().Contain("\"status\":\"UP\"", path);
            }
        }
        finally
        {
            await app.StopAsync();
            await app.DisposeAsync();
        }
    }

    [Fact]
    public void the_port_defaults_to_8080_and_uses_port_when_set()
    {
        PaymentsServiceApplication.HttpPort(new ConfigurationBuilder().Build()).Should().Be("8080");
        var configured = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["PORT"] = "9123" }).Build();
        PaymentsServiceApplication.HttpPort(configured).Should().Be("9123");
    }

    [Fact]
    public void payments_json_names_the_service_and_the_saga_defaults()
    {
        // Counterpart of paymentsYmlReadsThePortFromPortWithDefault8080: the file is payments.json, the port has no placeholder.
        using var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "payments.json")));
        var saga = json.RootElement.GetProperty("Payments").GetProperty("Saga");
        saga.GetProperty("Timeout").GetString().Should().Be("00:05:00");
        saga.GetProperty("MaxResends").GetInt32().Should().Be(3);
        json.RootElement.GetProperty("Payments").GetProperty("Kafka").GetProperty("Group").GetString().Should().Be("payments-service");
    }
}
