namespace LoanServicing.LoanAdapterMessaging;

/// <summary>What the host decides: whether messaging runs, where the brokers are and how often the relay and the janitor run.</summary>
public sealed record MessagingSettings(bool Enabled, string BootstrapServers, TimeSpan RelayInterval, TimeSpan JanitorInterval);
