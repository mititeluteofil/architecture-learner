using System.Net;
using FluentAssertions;

namespace LoanServicing.Loans.Host.Tests;

public sealed class HealthEndpointsTest : IClassFixture<LoanServiceFactory>
{
    private readonly HttpClient _http;

    public HealthEndpointsTest(LoanServiceFactory factory) => _http = factory.CreateClient();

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
