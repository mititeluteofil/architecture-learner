using System.Text;
using Microsoft.Extensions.Configuration;

namespace LoanServicing.PaymentsService.Bootstrap;

/// <summary>
/// Turns <c>DATABASE_URL=postgres://user:pass@host:5432/db</c> (infra/CONTRACT.md, ADR-0016) into an Npgsql connection
/// string; the counterpart of Java's <c>DatabaseUrlEnvironmentPostProcessor</c> of payments-service. It wins over
/// <c>ConnectionStrings:Payments</c>, such as the Local profile's.
/// </summary>
public static class DatabaseUrl
{
    public const string Variable = "DATABASE_URL";
    public const string ConnectionStringName = "Payments";

    /// <summary>Npgsql settings in order: Host, Port, Database, the query parameters, Username, Password.</summary>
    public static IReadOnlyList<KeyValuePair<string, string>> Translate(string databaseUrl)
    {
        ArgumentNullException.ThrowIfNull(databaseUrl);
        if (!Uri.TryCreate(databaseUrl, UriKind.Absolute, out var uri))
        {
            throw new ArgumentException("DATABASE_URL is not a valid URL");
        }

        if (uri.Scheme is not ("postgres" or "postgresql"))
        {
            throw new ArgumentException($"DATABASE_URL must start with postgres:// but has scheme {uri.Scheme}");
        }

        if (string.IsNullOrEmpty(uri.Host))
        {
            throw new ArgumentException("DATABASE_URL has no host");
        }

        var settings = new List<KeyValuePair<string, string>>
        {
            new("Host", uri.Host),
            new("Port", (uri.Port == -1 ? 5432 : uri.Port).ToString(System.Globalization.CultureInfo.InvariantCulture)),
            new("Database", Decode(uri.AbsolutePath.TrimStart('/'))),
        };
        foreach (var pair in uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var eq = pair.IndexOf('=');
            var name = Decode(eq < 0 ? pair : pair[..eq]);
            // The JDBC form of the contract: currentSchema is Npgsql's Search Path.
            settings.Add(new KeyValuePair<string, string>(
                name == "currentSchema" ? "Search Path" : name,
                eq < 0 ? "" : Decode(pair[(eq + 1)..])));
        }

        var userInfo = uri.UserInfo;
        if (userInfo.Length > 0)
        {
            var colon = userInfo.IndexOf(':');
            settings.Add(new("Username", Decode(colon < 0 ? userInfo : userInfo[..colon])));
            if (colon >= 0)
            {
                settings.Add(new("Password", Decode(userInfo[(colon + 1)..])));
            }
        }

        return settings;
    }

    /// <summary><c>DATABASE_URL</c> wins, else <c>ConnectionStrings:Payments</c>.</summary>
    public static string ConnectionString(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var url = configuration[Variable];
        if (!string.IsNullOrWhiteSpace(url))
        {
            return ToConnectionString(Translate(url.Trim()));
        }

        var configured = configuration.GetConnectionString(ConnectionStringName);
        return string.IsNullOrWhiteSpace(configured)
            ? throw new InvalidOperationException(
                $"No database configured: set {Variable} or ConnectionStrings:{ConnectionStringName}")
            : configured;
    }

    /// <summary>Quoted by hand: System.Data.Common is reserved for the persistence adapter (ADR-0012).</summary>
    internal static string ToConnectionString(IEnumerable<KeyValuePair<string, string>> settings)
    {
        var text = new StringBuilder();
        foreach (var (key, value) in settings)
        {
            text.Append(key).Append("=\"").Append(value.Replace("\"", "\"\"")).Append("\";");
        }

        return text.ToString();
    }

    /// <summary>Percent-decoding only: a literal '+' in a password stays a plus.</summary>
    private static string Decode(string raw) => Uri.UnescapeDataString(raw);
}
