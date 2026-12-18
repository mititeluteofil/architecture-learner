using System.Xml;
using LoanServicing.LoanAdapterMessaging;
using Microsoft.Extensions.Configuration;

namespace LoanServicing.LoanBootstrap;

/// <summary>
/// The settings of the runtime contract, read lazily from <see cref="IConfiguration"/>. Keys keep their Spring names
/// (<c>loan.messaging.enabled</c>); each also accepts its environment form (<c>LOAN_MESSAGING_ENABLED</c>). Durations are ISO-8601.
/// </summary>
internal static class LoanSettings
{
    internal const string MessagingEnabled = "loan.messaging.enabled";
    internal const string RelayInterval = "loan.outbox.relay.interval";
    internal const string JanitorInterval = "loan.outbox.janitor.interval";
    internal const string IdempotencyTtl = "loan.idempotency.ttl";
    internal const string MigrationsEnabled = "migrations.enabled";
    internal const string MigrationsLocation = "migrations.location";
    internal const string KafkaBootstrapServers = "KAFKA_BOOTSTRAP_SERVERS";

    internal static MessagingSettings Messaging(IConfiguration configuration) => new(
        Flag(configuration, MessagingEnabled, true),
        configuration[KafkaBootstrapServers] is { Length: > 0 } servers ? servers : "localhost:9092",
        Duration(configuration, RelayInterval, "PT0.5S"),
        Duration(configuration, JanitorInterval, "PT1H"));

    /// <summary>ADR-0015: keys expire after 24 hours.</summary>
    internal static TimeSpan IdempotencyTimeToLive(IConfiguration configuration) => Duration(configuration, IdempotencyTtl, "PT24H");

    internal static bool Flag(IConfiguration configuration, string key, bool fallback) =>
        Value(configuration, key) is { } text ? bool.Parse(text) : fallback;

    internal static string? Value(IConfiguration configuration, string key)
    {
        string? value = configuration[key];
        if (string.IsNullOrWhiteSpace(value))
        {
            value = configuration[key.ToUpperInvariant().Replace('.', '_')];
        }

        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    private static TimeSpan Duration(IConfiguration configuration, string key, string fallback) =>
        XmlConvert.ToTimeSpan(Value(configuration, key) ?? fallback);
}
