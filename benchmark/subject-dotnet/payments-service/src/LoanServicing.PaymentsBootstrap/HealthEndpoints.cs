using System.Text.Json;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace LoanServicing.PaymentsBootstrap;

/// <summary>
/// The health URLs of the runtime contract (ADR-0016): <c>/health/live</c> and <c>/health/ready</c>, plus the ones
/// Spring Boot Actuator had: <c>/health</c>, <c>/health/liveness</c> and <c>/health/readiness</c>. The body is
/// <c>{"status":"UP"}</c>, and 503 with <c>DOWN</c> when a check fails.
/// </summary>
internal static class HealthEndpoints
{
    internal const string Live = "live";
    internal const string Ready = "ready";

    private static readonly string[] Groups = ["live", "liveness", "ready", "readiness"];

    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        MapGroup(endpoints, "/health/live", Live);
        MapGroup(endpoints, "/health/liveness", Live);
        MapGroup(endpoints, "/health/ready", Ready);
        MapGroup(endpoints, "/health/readiness", Ready);
        endpoints.MapHealthChecks("/health", new HealthCheckOptions { ResponseWriter = (context, report) => Write(context, report, listGroups: true) })
            .WithMetadata(new HttpMethodMetadata(["GET"]));
    }

    private static void MapGroup(IEndpointRouteBuilder endpoints, string path, string tag) =>
        endpoints.MapHealthChecks(
                path,
                new HealthCheckOptions
                {
                    Predicate = registration => registration.Tags.Contains(tag),
                    ResponseWriter = (context, report) => Write(context, report, listGroups: false),
                })
            .WithMetadata(new HttpMethodMetadata(["GET"]));

    private static async Task Write(HttpContext context, HealthReport report, bool listGroups)
    {
        context.Response.ContentType = "application/json";
        await using var writer = new Utf8JsonWriter(context.Response.Body);
        writer.WriteStartObject();
        writer.WriteString("status", report.Status == HealthStatus.Unhealthy ? "DOWN" : "UP");
        if (listGroups)
        {
            writer.WriteStartArray("groups");
            foreach (string group in Groups)
            {
                writer.WriteStringValue(group);
            }

            writer.WriteEndArray();
        }

        writer.WriteEndObject();
    }
}
