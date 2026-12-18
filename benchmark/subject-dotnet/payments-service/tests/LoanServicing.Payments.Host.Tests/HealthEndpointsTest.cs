using System.Net;
using FluentAssertions;

namespace LoanServicing.Payments.Host.Tests;

public sealed class HealthEndpointsTest : IClassFixture<PaymentsServiceFactory>
{
    private readonly HttpClient _http;

    public HealthEndpointsTest(PaymentsServiceFactory factory) => _http = factory.CreateClient();

    [Fact]
    public async Task LivenessIsUp()
    {
        var response = await _http.GetAsync("/health/live");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync()).Should().Contain("\"status\":\"UP\"");
    }

    [Fact]
    public async Task ReadinessIsUp()
    {
        var response = await _http.GetAsync("/health/ready");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync()).Should().Contain("\"status\":\"UP\"");
    }
}
