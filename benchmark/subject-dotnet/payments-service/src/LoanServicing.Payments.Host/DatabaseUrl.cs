using System.Globalization;
using System.Text;

namespace LoanServicing.Payments.Host;

/// <summary>
/// Translates the contract's <c>DATABASE_URL</c> (<c>postgres://user:pass@host:5432/db?sslmode=require</c>) into the
/// Npgsql connection string at <c>ConnectionStrings:Payments</c> (ADR-0016). Only <c>sslmode</c> is read from the
/// query (Java keeps the whole query). A <c>jdbc:postgresql://</c> URL is accepted; a <c>key=value</c> connection
/// string is passed through unchanged.
/// </summary>
public static class DatabaseUrl
{
    public const string ConnectionStringKey = "ConnectionStrings:Payments";

    /// <summary>Adds the translated connection string as the last (winning) source, only when a URL is set.</summary>
    public static void Apply(IConfigurationBuilder configuration, string? databaseUrl)
    {
        if (string.IsNullOrWhiteSpace(databaseUrl))
        {
            return;
        }

        configuration.AddInMemoryCollection(Translate(databaseUrl));
    }

    public static IReadOnlyDictionary<string, string?> Translate(string databaseUrl)
    {
        if (!databaseUrl.Contains("://", StringComparison.Ordinal) && databaseUrl.Contains('=', StringComparison.Ordinal))
        {
            return Single(databaseUrl);
        }

        var text = databaseUrl.StartsWith("jdbc:", StringComparison.Ordinal) ? databaseUrl["jdbc:".Length..] : databaseUrl;
        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri)
            || (uri.Scheme != "postgres" && uri.Scheme != "postgresql"))
        {
            var scheme = Uri.TryCreate(text, UriKind.Absolute, out var other) ? other.Scheme : "unknown";
            throw new ArgumentException("DATABASE_URL must be a postgres:// URL, got scheme " + scheme);
        }

        var connection = new StringBuilder();
        Append(connection, "Host", uri.DnsSafeHost);
        if (uri.Port != -1)
        {
            Append(connection, "Port", uri.Port.ToString(CultureInfo.InvariantCulture));
        }

        var database = Uri.UnescapeDataString(uri.AbsolutePath.TrimStart('/'));
        if (database.Length > 0)
        {
            Append(connection, "Database", database);
        }

        if (uri.UserInfo.Length > 0)
        {
            var colon = uri.UserInfo.IndexOf(':');
            Append(connection, "Username", Uri.UnescapeDataString(colon < 0 ? uri.UserInfo : uri.UserInfo[..colon]));
            if (colon >= 0)
            {
                Append(connection, "Password", Uri.UnescapeDataString(uri.UserInfo[(colon + 1)..]));
            }
        }

        var sslMode = SslMode(uri.Query);
        if (sslMode is not null)
        {
            Append(connection, "SSL Mode", sslMode);
        }

        return Single(connection.ToString());
    }

    private static Dictionary<string, string?> Single(string connectionString) =>
        new() { [ConnectionStringKey] = connectionString };

    private static string? SslMode(string query)
    {
        foreach (var pair in query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var equals = pair.IndexOf('=');
            if (equals < 0 || Uri.UnescapeDataString(pair[..equals]) != "sslmode")
            {
                continue;
            }

            return Uri.UnescapeDataString(pair[(equals + 1)..]).ToLowerInvariant() switch
            {
                "disable" => "Disable",
                "allow" => "Allow",
                "prefer" => "Prefer",
                "require" => "Require",
                "verify-ca" => "VerifyCA",
                "verify-full" => "VerifyFull",
                _ => null,
            };
        }

        return null;
    }

    private static void Append(StringBuilder connection, string key, string value)
    {
        if (connection.Length > 0)
        {
            connection.Append(';');
        }

        var needsQuotes = value.Length == 0 || value.Any(c => c is ';' or '"' or '=' or '\'')
            || char.IsWhiteSpace(value[0]) || char.IsWhiteSpace(value[^1]);
        connection.Append(key).Append('=');
        connection.Append(needsQuotes ? "\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"" : value);
    }
}
