using LoanServicing.LoanService.Adapter.Web;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;

namespace LoanServicing.LoanService.Bootstrap;

public static class LoanServiceApplication
{
    public const string DefaultPort = "8080";

    public static WebApplication Build(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        // infra/CONTRACT.md: the port comes from PORT.
        builder.WebHost.UseUrls($"http://+:{HttpPort(builder.Configuration)}");
        builder.Services.AddLoanService();
        builder.Services.AddLoanWebAdapter();
        builder.Services.AddLoanHealthChecks();

        var app = builder.Build();
        app.MapLoanWebAdapter();
        app.MapLoanHealthEndpoints();
        return app;
    }

    /// <summary><c>PORT</c> (environment variable or <c>--PORT=</c>), 8080 when unset; .NET config has no <c>${PORT:8080}</c> placeholder.</summary>
    public static string HttpPort(IConfiguration configuration) =>
        string.IsNullOrWhiteSpace(configuration["PORT"]) ? DefaultPort : configuration["PORT"]!;
}
