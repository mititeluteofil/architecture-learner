using System.Data.Common;
using Microsoft.Extensions.Configuration;

namespace LoanServicing.PaymentsBootstrap;

/// <summary>
/// Translates the runtime contract's <c>DATABASE_URL</c> (<c>postgres://user:password@host:5432/db</c>) into a connection
/// string (ADR-0016). Without the variable the connection string of <c>ConnectionStrings:Payments</c> in
/// <c>payments-service.json</c> is used, so local runs and tests use the defaults.
/// </summary>
public static class DatabaseUrl
{
    internal const string Variable = "DATABASE_URL";
    internal const string DefaultKey = "ConnectionStrings:Payments";
    internal const string LocalDefault = "Host=localhost;Port=5432;Database=loans;Username=payments;Password=payments";

    /// <summary><c>DATABASE_URL</c> if it is not blank, else the configured default.</summary>
    public static string ConnectionString(IConfiguration configuration)
    {
        string? url = configuration[Variable];
        if (!string.IsNullOrWhiteSpace(url))
        {
            return Translate(url.Trim());
        }

        return configuration[DefaultKey] ?? LocalDefault;
    }

    /// <summary>Never put the URL in an error message: it contains the password.</summary>
    public static string Translate(string databaseUrl)
    {
        ArgumentNullException.ThrowIfNull(databaseUrl);
        if (!Uri.TryCreate(databaseUrl, UriKind.Absolute, out Uri? uri))
        {
            throw new ArgumentException(Variable + " is not a valid URI");
        }

        if (uri.Scheme != "postgres" && uri.Scheme != "postgresql")
        {
            throw new ArgumentException(Variable + " must start with postgres:// or postgresql://");
        }

        string path = uri.GetComponents(UriComponents.Path, UriFormat.UriEscaped);
        if (uri.HostNameType == UriHostNameType.Unknown || uri.Host.Length == 0 || path.Length < 1)
        {
            throw new ArgumentException(Variable + " must name a host and a database");
        }

        var builder = new DbConnectionStringBuilder
        {
            ["Host"] = uri.Host,
            ["Port"] = uri.Port == -1 ? 5432 : uri.Port,
            ["Database"] = Decode(path),
        };
        string userInfo = uri.GetComponents(UriComponents.UserInfo, UriFormat.UriEscaped);
        if (userInfo.Length > 0)
        {
            int colon = userInfo.IndexOf(':', StringComparison.Ordinal);
            builder["Username"] = Decode(colon < 0 ? userInfo : userInfo[..colon]);
            if (colon >= 0)
            {
                builder["Password"] = Decode(userInfo[(colon + 1)..]);
            }
        }

        foreach (string pair in uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            int equals = pair.IndexOf('=', StringComparison.Ordinal);
            string name = Decode(equals < 0 ? pair : pair[..equals]);
            builder[name] = equals < 0 ? string.Empty : Decode(pair[(equals + 1)..]);
        }

        return builder.ConnectionString;
    }

    /// <summary>Percent-decoding only: a literal '+' in a password stays a '+'.</summary>
    private static string Decode(string raw) => Uri.UnescapeDataString(raw);
}
