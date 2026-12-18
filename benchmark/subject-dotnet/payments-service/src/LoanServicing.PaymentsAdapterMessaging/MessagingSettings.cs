namespace LoanServicing.PaymentsAdapterMessaging;

/// <summary>
/// What the host decides: whether messaging runs (<c>payments.messaging.enabled</c>), where the brokers are, how often the
/// relay and the janitor run, the consumer group and retry policy of the two listeners (ADR-0024), and the two switches
/// that Spring Boot calls <c>spring.kafka.admin.auto-create</c> and <c>spring.kafka.listener.auto-startup</c>.
/// </summary>
public sealed record MessagingSettings(
    bool Enabled,
    string BootstrapServers,
    TimeSpan RelayInterval,
    TimeSpan JanitorInterval,
    string GroupId,
    TimeSpan RetryInitialInterval,
    TimeSpan RetryMaxInterval,
    int RetryAttempts,
    bool AdminAutoCreate,
    bool ListenerAutoStartup)
{
    public const string DefaultGroupId = "payments-service";

    /// <summary>The defaults of the runtime contract, for the parts a caller does not care about.</summary>
    public MessagingSettings(bool enabled, string bootstrapServers, TimeSpan relayInterval, TimeSpan janitorInterval)
        : this(enabled, bootstrapServers, relayInterval, janitorInterval, DefaultGroupId,
            TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(30), 5, true, true)
    {
    }
}
